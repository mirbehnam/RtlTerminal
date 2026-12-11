using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RtlTerminal.Tools;

namespace RtlTerminal.Downloads;

/// <summary>Disposable artifacts only. Installed tools, Skills and active voice models never live here.</summary>
internal sealed class ArtifactCache
{
    private sealed record Entry(string Identity, string Hash, long Size, DateTimeOffset Accessed);
    private sealed record Partial(string Identity, string? ETag, DateTimeOffset Started);
    private readonly string directory;
    private readonly DownloadService downloads;
    private readonly ArtifactCachePolicy policy;
    private readonly AsyncSingleFlight<DownloadArtifact> flights = new();
    private readonly object progressGate = new();
    private readonly Dictionary<string, List<IProgress<DownloadProgress>>> listeners = new();
    internal ArtifactCache(DownloadService downloads, string? directory = null, ArtifactCachePolicy? policy = null)
    {
        this.downloads = downloads;
        this.directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Cache", "Downloads");
        this.policy = policy ?? ArtifactCachePolicy.Default;
        if (this.policy.MaximumBytes <= 0 || this.policy.Retention <= TimeSpan.Zero || this.policy.PartialRetention <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(policy));
    }
    private static string Identity(DownloadRequest request, string artifact, string version, string signatureIdentity) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', "artifact-v1", artifact, version,
            request.Source.AbsoluteUri, request.Sha256?.ToUpperInvariant(), request.ExpectedSize, request.MaximumBytes,
            request.Policy.Id, string.Join(',', request.Policy.Hosts.Order()), request.Policy.Redirects, request.Policy.AllowLoopbackHttp,
            request.Policy.Deadline.Ticks, request.Policy.ReadTimeout.Ticks, request.Policy.HeaderTimeout.Ticks, request.Policy.Retries, signatureIdentity))));
    internal async Task<DownloadArtifact> FetchAsync(DownloadRequest request, string artifact, string version,
        CancellationToken ct, IProgress<DownloadProgress>? progress = null, bool resume = true,
        Func<string, CancellationToken, Task<bool>>? verifySignature = null, string signatureIdentity = "")
    {
        request.Validate();
        if (request.MaximumBytes > policy.MaximumBytes || artifact.Length > 256 || version.Length > 256 ||
            verifySignature is not null && signatureIdentity.Length == 0)
            throw new DownloadException(DownloadErrorKind.Size, "Artifact exceeds cache limits or lacks a signature policy identity.");
        var identity = Identity(request, artifact, version, signatureIdentity);
        if (progress is not null) lock (progressGate)
        {
            if (!listeners.TryGetValue(identity, out var group)) listeners[identity] = group = [];
            group.Add(progress);
        }
        try
        {
            var result = await flights.RunAsync(identity, token => FetchCoreAsync(request, identity, token, resume, verifySignature), ct).ConfigureAwait(false);
            DownloadIntegrity.NoLinks(result.Path);
            return result with { Lease = new FileStream(result.Path, FileMode.Open, FileAccess.Read, FileShare.Read) };
        }
        finally
        {
            if (progress is not null) lock (progressGate)
            {
                if (listeners.TryGetValue(identity, out var group)) { group.Remove(progress); if (group.Count == 0) listeners.Remove(identity); }
            }
        }
    }
    private void Report(string identity, DownloadProgress value)
    {
        IProgress<DownloadProgress>[] targets;
        lock (progressGate) targets = listeners.TryGetValue(identity, out var group) ? group.ToArray() : [];
        foreach (var target in targets)
            try { target.Report(value); } catch (Exception ex) { Trace.TraceWarning("Download progress callback: {0}", ex.GetType().Name); }
    }
    private sealed class InlineProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    { public void Report(DownloadProgress value) => report(value); }
    private async Task<DownloadArtifact> FetchCoreAsync(DownloadRequest request, string identity, CancellationToken ct, bool resume,
        Func<string, CancellationToken, Task<bool>>? verifySignature)
    {
        DownloadIntegrity.NoLinks(directory); Directory.CreateDirectory(directory);
        // A cache-wide cross-process lease also bounds temporary storage/reservations.
        using var lease = await LockAsync(Path.Combine(directory, "cache.lock"), ct).ConfigureAwait(false);
        var path = Path.Combine(directory, identity + ".bin");
        var metadata = Path.Combine(directory, identity + ".json");
        var partial = Path.Combine(directory, identity + ".part");
        var statePath = Path.Combine(directory, identity + ".resume.json");
        DownloadIntegrity.NoLinks(path); DownloadIntegrity.NoLinks(partial);
        try
        {
            Interlocked.Increment(ref ToolActivity.DownloadDiskReads);
            var cached = await ReadAsync<Entry>(metadata, ct).ConfigureAwait(false);
            if (cached is not null && cached.Identity == identity && cached.Size <= request.MaximumBytes &&
                (request.Sha256 is null || request.Sha256.Equals(cached.Hash, StringComparison.OrdinalIgnoreCase)) &&
                File.Exists(path) && await DownloadIntegrity.MatchesAsync(path, cached.Size, cached.Hash, ct).ConfigureAwait(false) &&
                (verifySignature is null || await verifySignature(path, ct).ConfigureAwait(false)))
            {
                await WriteAsync(metadata, cached with { Accessed = DateTimeOffset.UtcNow }, ct).ConfigureAwait(false);
                Report(identity, new("Cached artifact verified", cached.Size, cached.Size, 0, 0));
                return new(path, cached.Size, cached.Hash, request.Sha256 is not null, true);
            }
            DownloadIntegrity.DeleteIfExists(path); DownloadIntegrity.DeleteIfExists(metadata);
            await CleanCoreAsync(identity, request.MaximumBytes, false, ct).ConfigureAwait(false);
            var state = await ReadAsync<Partial>(statePath, ct).ConfigureAwait(false);
            if (!resume || request.Sha256 is null || state?.Identity != identity || state.ETag is null ||
                state.ETag.StartsWith("W/", StringComparison.Ordinal) || DateTimeOffset.UtcNow - state.Started > policy.PartialRetention ||
                File.Exists(partial) && new FileInfo(partial).Length > request.MaximumBytes)
            {
                DownloadIntegrity.DeleteIfExists(partial); DownloadIntegrity.DeleteIfExists(statePath); state = null;
            }
            DownloadIntegrity.NoLinks(partial);
            await using (var output = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                output.Position = output.Length;
                await downloads.TransferAsync(request, output, state?.ETag, new InlineProgress(p => Report(identity, p)), ct,
                    etag => WriteResume(statePath, new(identity, etag, state?.Started ?? DateTimeOffset.UtcNow))).ConfigureAwait(false);
            }
            Report(identity, new("Verifying integrity", new FileInfo(partial).Length, request.ExpectedSize, 0, 0));
            var hash = await DownloadIntegrity.HashAsync(partial, ct).ConfigureAwait(false);
            if (request.Sha256 is not null && !hash.Equals(request.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new DownloadException(DownloadErrorKind.Integrity, "Published artifact hash did not match.");
            if (verifySignature is not null && !await verifySignature(partial, ct).ConfigureAwait(false))
                throw new DownloadException(DownloadErrorKind.Integrity, "Artifact signature verification failed.");
            ct.ThrowIfCancellationRequested();
            var length = new FileInfo(partial).Length;
            File.Move(partial, path, true);
            await WriteAsync(metadata, new Entry(identity, hash, length, DateTimeOffset.UtcNow), ct).ConfigureAwait(false);
            DownloadIntegrity.DeleteIfExists(statePath);
            return new(path, length, hash, request.Sha256 is not null, false);
        }
        catch (DownloadException ex) when (ex.Kind is DownloadErrorKind.Integrity or DownloadErrorKind.Size or DownloadErrorKind.InvalidSource)
        {
            DownloadIntegrity.DeleteIfExists(partial); DownloadIntegrity.DeleteIfExists(statePath); throw;
        }
        finally
        {
            if (!resume || request.Sha256 is null) { DownloadIntegrity.DeleteIfExists(partial); DownloadIntegrity.DeleteIfExists(statePath); }
        }
    }
    private static void WriteResume(string path, Partial state)
    {
        var temporary = path + ".tmp";
        DownloadIntegrity.NoLinks(path); DownloadIntegrity.NoLinks(temporary);
        try { File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state)); File.Move(temporary, path, true); }
        finally { DownloadIntegrity.DeleteIfExists(temporary); }
    }
    internal async Task ClearAsync(CancellationToken ct)
    {
        DownloadIntegrity.NoLinks(directory); if (!Directory.Exists(directory)) return;
        using var lease = await LockAsync(Path.Combine(directory, "cache.lock"), ct).ConfigureAwait(false);
        await CleanCoreAsync("", 0, true, ct).ConfigureAwait(false);
    }
    private Task CleanCoreAsync(string keep, long reserve, bool clear, CancellationToken ct)
    {
        var files = new DirectoryInfo(directory).EnumerateFiles().Where(f => !f.Name.EndsWith(".lock", StringComparison.Ordinal)).Take(2049).ToArray();
        if (files.Length > 2048) throw new DownloadException(DownloadErrorKind.Storage, "Artifact cache contains too many files. Clear it before retrying.");
        var total = files.Sum(f => f.Length);
        foreach (var group in files.Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Name, "^[A-F0-9]{64}\\.", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            .GroupBy(f => f.Name[..64]).OrderBy(g => g.Max(f => f.LastWriteTimeUtc)))
        {
            ct.ThrowIfCancellationRequested(); if (group.Key == keep) continue;
            var age = DateTime.UtcNow - group.Max(f => f.LastWriteTimeUtc);
            var retention = group.Any(f => f.Extension == ".bin") ? policy.Retention : policy.PartialRetention;
            if (!clear && age < retention && total + reserve <= policy.MaximumBytes) continue;
            foreach (var file in group.OrderBy(f => f.Extension == ".bin" ? 0 : 1))
            {
                var length = file.Length;
                DownloadIntegrity.DeleteIfExists(file.FullName);
                if (!File.Exists(file.FullName)) total -= length;
                else break; // Preserve metadata for a leased artifact as well.
            }
        }
        if (!clear && total + reserve > policy.MaximumBytes) throw new DownloadException(DownloadErrorKind.Storage, "Download cache is full or in use. Clear unused artifacts and retry.");
        return Task.CompletedTask;
    }
    private static async Task<T?> ReadAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            DownloadIntegrity.NoLinks(path);
            if (!File.Exists(path) || new FileInfo(path).Length > 16384) return default;
            return JsonSerializer.Deserialize<T>(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { Trace.TraceWarning("Artifact metadata: {0}", ex.GetType().Name); return default; }
    }
    private static async Task WriteAsync<T>(string path, T data, CancellationToken ct)
    {
        var temp = path + ".tmp";
        DownloadIntegrity.NoLinks(path); DownloadIntegrity.NoLinks(temp);
        try { await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(data), ct).ConfigureAwait(false); File.Move(temp, path, true); }
        finally { DownloadIntegrity.DeleteIfExists(temp); }
    }
    internal static async Task<FileStream> LockAsync(string path, CancellationToken ct)
    {
        DownloadIntegrity.NoLinks(path);
        var watch = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException) when (watch.Elapsed < TimeSpan.FromSeconds(30)) { await Task.Delay(100, ct).ConfigureAwait(false); }
            catch (IOException ex) { throw new DownloadException(DownloadErrorKind.Conflict, "Another operation is using this cache or package. Retry later.", ex); }
        }
    }
}
