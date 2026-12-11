using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using RtlTerminal.Tools;

namespace RtlTerminal.Downloads;

/// <summary>Feature-independent, system-proxy HTTP transport. Never executes downloaded content.</summary>
internal sealed class DownloadService : IDisposable
{
    private readonly HttpClient http;
    private readonly bool ownsHttp;
    private readonly SemaphoreSlim connections = new(3, 3);
    private readonly CancellationTokenSource stop = new();
    internal DownloadService(HttpClient? http = null)
    {
        Interlocked.Increment(ref ToolActivity.DownloadServices);
        ownsHttp = http is null;
        this.http = http ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10), MaxConnectionsPerServer = 3
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }
    internal async Task<DownloadBytes> GetBytesAsync(DownloadRequest request, CancellationToken ct, IProgress<DownloadProgress>? progress = null)
    {
        request.Validate();
        if (request.MaximumBytes > 16 * 1024 * 1024) throw new DownloadException(DownloadErrorKind.Size, "Metadata must use a bounded memory request.");
        using var output = new MemoryStream();
        var (etag, modified, notModified, _) = await TransferAsync(request, output, null, progress, ct).ConfigureAwait(false);
        return new(output.ToArray(), etag, modified, notModified);
    }
    internal async Task<(string? ETag, string? Modified, bool NotModified, long Size)> TransferAsync(
        DownloadRequest request, Stream output, string? resumeETag, IProgress<DownloadProgress>? progress, CancellationToken ct, Action<string?>? receivedETag = null)
    {
        request.Validate();
        using var overall = CancellationTokenSource.CreateLinkedTokenSource(ct, stop.Token);
        overall.CancelAfter(request.Policy.Deadline);
        await connections.WaitAsync(overall.Token).ConfigureAwait(false);
        var watch = Stopwatch.StartNew();
        var lastReport = TimeSpan.MinValue; long lastBytes = output.Length;
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                overall.Token.ThrowIfCancellationRequested();
                try
                {
                    var offset = output.Length;
                    using var response = await ResponseAsync(request, offset, resumeETag, overall.Token).ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        if (offset > 0 || request.ETag is null && request.LastModified is null)
                            throw new DownloadException(DownloadErrorKind.Http, "Unexpected conditional response.");
                        return (request.ETag, request.LastModified, true, 0);
                    }
                    if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                    {
                        if (attempt < request.Policy.Retries)
                        {
                            var pause = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMilliseconds(500 * (attempt + 1));
                            await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(pause.TotalMilliseconds, 100, 2000)), overall.Token).ConfigureAwait(false);
                            continue;
                        }
                        throw new DownloadException(response.StatusCode == HttpStatusCode.TooManyRequests ? DownloadErrorKind.RateLimit : DownloadErrorKind.Http,
                            response.StatusCode == HttpStatusCode.TooManyRequests ? "Download rate limit reached. Retry later." : "Download server is unavailable. Retry later.");
                    }
                    if (!response.IsSuccessStatusCode) throw new DownloadException(DownloadErrorKind.Http, "Download returned HTTP " + (int)response.StatusCode + ".");
                    var etag = response.Headers.ETag?.ToString();
                    long? total = response.Content.Headers.ContentLength;
                    if (offset > 0 && response.StatusCode == HttpStatusCode.PartialContent)
                    {
                        var range = response.Content.Headers.ContentRange;
                        if (resumeETag is null || resumeETag.StartsWith("W/", StringComparison.Ordinal) || etag != resumeETag || range?.From != offset || range.To < offset || range.Length is null)
                            throw new DownloadException(DownloadErrorKind.Integrity, "Resumed content identity or byte range changed.");
                        total = range.Length;
                    }
                    else
                    {
                        if (response.StatusCode == HttpStatusCode.PartialContent) throw new DownloadException(DownloadErrorKind.Integrity, "Unexpected partial content.");
                        output.SetLength(0); output.Position = 0; offset = 0;
                    }
                    if (total > request.MaximumBytes || request.ExpectedSize is not null && total is not null && total != request.ExpectedSize)
                        throw new DownloadException(DownloadErrorKind.Size, "Download size differs from the allowed contract.");
                    receivedETag?.Invoke(etag);
                    progress?.Report(new("Receiving headers", offset, total ?? request.ExpectedSize, 0, 0));
                    await using var input = await response.Content.ReadAsStreamAsync(overall.Token).ConfigureAwait(false);
                    var buffer = new byte[65536];
                    using var read = CancellationTokenSource.CreateLinkedTokenSource(overall.Token);
                    while (true)
                    {
                        read.CancelAfter(request.Policy.ReadTimeout);
                        var count = await input.ReadAsync(buffer, read.Token).ConfigureAwait(false);
                        read.CancelAfter(Timeout.InfiniteTimeSpan);
                        if (count == 0) break;
                        if (output.Length + count > request.MaximumBytes) throw new DownloadException(DownloadErrorKind.Size, "Download exceeds its allowed size.");
                        await output.WriteAsync(buffer.AsMemory(0, count), overall.Token).ConfigureAwait(false);
                        if (lastReport == TimeSpan.MinValue || watch.Elapsed - lastReport >= TimeSpan.FromMilliseconds(150))
                        {
                            var seconds = Math.Max(.001, lastReport == TimeSpan.MinValue ? watch.Elapsed.TotalSeconds : (watch.Elapsed - lastReport).TotalSeconds);
                            progress?.Report(new("Downloading", output.Length, total ?? request.ExpectedSize, Math.Max(0, output.Length - lastBytes) / seconds, Math.Max(0, output.Length - offset) / Math.Max(.001, watch.Elapsed.TotalSeconds)));
                            lastReport = watch.Elapsed; lastBytes = output.Length;
                        }
                    }
                    if (request.ExpectedSize is { } expected && output.Length != expected || total is { } declared && output.Length != declared)
                        throw new IOException("Download ended before the expected bytes arrived.");
                    await output.FlushAsync(overall.Token).ConfigureAwait(false);
                    if (request.Sha256 is not null)
                    {
                        output.Position = 0;
                        var hash = Convert.ToHexString(await SHA256.HashDataAsync(output, overall.Token).ConfigureAwait(false));
                        if (!hash.Equals(request.Sha256, StringComparison.OrdinalIgnoreCase)) throw new DownloadException(DownloadErrorKind.Integrity, "Published SHA-256 verification failed.");
                    }
                    progress?.Report(new("Downloaded", output.Length, output.Length, 0, Math.Max(0, output.Length - offset) / Math.Max(.001, watch.Elapsed.TotalSeconds)));
                    Trace.TraceInformation("Download completed: bytes={0}; retries={1}; ms={2}", output.Length, attempt, watch.ElapsedMilliseconds);
                    return (etag, response.Content.Headers.LastModified?.ToString("R"), false, output.Length);
                }
                catch (Exception ex) when (attempt < request.Policy.Retries && ex is HttpRequestException or IOException && ex is not DownloadException)
                {
                    // Retry a fresh byte stream; resumption is performed only across validated artifact requests.
                    output.SetLength(0); output.Position = 0; resumeETag = null;
                    await Task.Delay(TimeSpan.FromMilliseconds(300 * (attempt + 1)), overall.Token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested && !stop.IsCancellationRequested)
        { throw new DownloadException(DownloadErrorKind.Timeout, "Download timed out.", ex); }
        catch (HttpRequestException ex) { throw new DownloadException(DownloadErrorKind.Http, "Could not reach the download source.", ex); }
        finally { connections.Release(); }
    }
    private async Task<HttpResponseMessage> ResponseAsync(DownloadRequest request, long offset, string? resumeETag, CancellationToken ct)
    {
        var uri = request.Source;
        for (var redirects = 0; ; redirects++)
        {
            request.Policy.Validate(uri);
            using var message = new HttpRequestMessage(HttpMethod.Get, uri);
            message.Headers.UserAgent.ParseAdd(request.UserAgent);
            if (request.Accept is not null) message.Headers.TryAddWithoutValidation("Accept", request.Accept);
            if (offset == 0)
            {
                if (request.ETag is not null) message.Headers.TryAddWithoutValidation("If-None-Match", request.ETag);
                if (request.LastModified is not null) message.Headers.TryAddWithoutValidation("If-Modified-Since", request.LastModified);
            }
            if (offset > 0 && resumeETag is not null)
            {
                message.Headers.Range = new RangeHeaderValue(offset, null);
                message.Headers.TryAddWithoutValidation("If-Range", resumeETag);
            }
            using var header = CancellationTokenSource.CreateLinkedTokenSource(ct);
            header.CancelAfter(request.Policy.HeaderTimeout);
            Interlocked.Increment(ref ToolActivity.DownloadRequests);
            var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, header.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.StatusCode != HttpStatusCode.NotModified)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null || redirects >= request.Policy.Redirects)
                    throw new DownloadException(DownloadErrorKind.InvalidSource, "Download redirect is not permitted.");
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                continue;
            }
            return response;
        }
    }
    public void Dispose() { stop.Cancel(); if (ownsHttp) http.Dispose(); stop.Dispose(); }
}
