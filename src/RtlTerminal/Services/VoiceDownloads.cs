using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace RtlTerminal;

internal sealed record VoiceAsset(string Name, Uri Source, long Size, string Sha256, Uri? Mirror = null);

internal static class VoiceDownloads
{
    private const int BlockSize = 8 * 1024 * 1024;
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static async Task FetchAsync(VoiceAsset asset, string destination, Action<long> progress,
        CancellationToken cancellation, HttpClient? http = null)
    {
        http ??= Client;
        if (File.Exists(destination) && await MatchesAsync(asset, destination, cancellation))
        {
            progress(asset.Size);
            return;
        }

        var staging = destination + ".parts";
        Directory.CreateDirectory(staging);
        try
        {
            await DownloadAsync(http, asset, asset.Source, staging, progress, cancellation);
        }
        catch (Exception ex) when (asset.Mirror is not null && ex is HttpRequestException or IOException)
        {
            await DownloadAsync(http, asset, asset.Mirror, staging, progress, cancellation);
        }
        var combined = Path.Combine(staging, "complete");
        if (!await MatchesAsync(asset, combined, cancellation))
        {
            Directory.Delete(staging, true);
            throw new InvalidDataException("The download did not match the published SHA-256. Try downloading again.");
        }
        File.Move(combined, destination, overwrite: true);
        Directory.Delete(staging, true);
    }

    private static async Task DownloadAsync(HttpClient http, VoiceAsset asset, Uri source, string staging,
        Action<long> progress, CancellationToken cancellation)
    {
        var combined = Path.Combine(staging, "complete");
        if (File.Exists(combined) && new FileInfo(combined).Length == asset.Size)
        {
            progress(asset.Size);
            return;
        }
        var count = (int)((asset.Size + BlockSize - 1) / BlockSize);
        string Block(int index) => Path.Combine(staging, index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        long Length(int index) => Math.Min(BlockSize, asset.Size - (long)index * BlockSize);
        bool Complete(int index) => File.Exists(Block(index)) && new FileInfo(Block(index)).Length == Length(index);
        var existing = Enumerable.Range(0, count).Where(Complete).ToHashSet();
        var received = existing.Sum(Length);
        progress(received);
        void Advance(int bytes) => progress(Interlocked.Add(ref received, bytes));

        if (existing.Count < count)
        {
            var first = Enumerable.Range(0, count).First(index => !existing.Contains(index));
            if (!await FetchBlock(first, allowFull: true)) return;
            await Parallel.ForEachAsync(Enumerable.Range(0, count).Where(index => index != first && !existing.Contains(index)),
                new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = cancellation },
                async (index, token) => { await FetchBlock(index, allowFull: false, token); });
        }
        await using var output = File.Create(combined);
        for (var index = 0; index < count; index++)
        {
            await using var block = File.OpenRead(Block(index));
            await block.CopyToAsync(output, cancellation);
        }

        async Task<bool> FetchBlock(int index, bool allowFull, CancellationToken token = default)
        {
            if (token == default) token = cancellation;
            var start = (long)index * BlockSize;
            var end = start + Length(index) - 1;
            using var request = new HttpRequestMessage(HttpMethod.Get, source);
            request.Headers.Range = new RangeHeaderValue(start, end);
            request.Headers.UserAgent.ParseAdd("RtlTerminal/" + AppVersion.Display);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            using var response = await GetResponseAsync(http, request, token);
            response.EnsureSuccessStatusCode();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            if (allowFull && response.StatusCode == HttpStatusCode.OK)
            {
                if (response.Content.Headers.ContentLength is long size && size != asset.Size)
                    throw new IOException("The server returned a different file size.");
                Interlocked.Exchange(ref received, 0);
                progress(0);
                await CopyResponseAsync(response, combined, asset.Size, Advance, timeout.Token);
                return false;
            }
            var range = response.Content.Headers.ContentRange;
            if (response.StatusCode != HttpStatusCode.PartialContent || range?.From != start || range.To != end || range.Length != asset.Size)
                throw new IOException("The server returned an invalid download range.");
            var temp = Block(index) + ".tmp";
            await CopyResponseAsync(response, temp, Length(index), Advance, timeout.Token);
            File.Move(temp, Block(index), overwrite: true);
            return true;
        }
    }

    private static async Task<HttpResponseMessage> GetResponseAsync(HttpClient http, HttpRequestMessage request,
        CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try { return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new IOException("The download server did not respond. Retry to resume.");
        }
    }

    private static async Task CopyResponseAsync(HttpResponseMessage response, string target, long length,
        Action<int> advance, CancellationToken cancellation)
    {
        await using var input = await response.Content.ReadAsStreamAsync(cancellation);
        await using var output = File.Create(target);
        var buffer = new byte[128 * 1024];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation)) != 0)
        {
            total += count;
            if (total > length) throw new IOException("The download exceeded its published size.");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
            advance(count);
        }
        if (total != length) throw new IOException("The download ended early. Retry to resume.");
    }

    internal static Task<bool> MatchesAsync(VoiceAsset asset, string path, CancellationToken cancellation) =>
        MatchesAsync(path, asset.Size, asset.Sha256, cancellation);

    internal static async Task<bool> MatchesAsync(string path, long size, string sha256, CancellationToken cancellation)
    {
        await using var file = File.OpenRead(path);
        return file.Length == size &&
            Convert.ToHexString(await SHA256.HashDataAsync(file, cancellation))
                .Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}
