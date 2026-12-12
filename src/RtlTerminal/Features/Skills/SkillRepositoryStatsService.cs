using System.IO;
using System.Text.Json;

namespace RtlTerminal.Skills;

// Shares the bounded Skills transport. Independent cache/failure boundary: optional
// popularity data must never reject a catalog or block skill installation.
internal sealed class SkillRepositoryStatsService : IDisposable
{
    private readonly string directory;
    private readonly ISkillTransport transport;
    internal SkillRepositoryStatsService(string directory, ISkillTransport transport)
    {
        Interlocked.Increment(ref SkillActivity.Services);
        this.directory = directory; this.transport = transport;
    }
    private readonly object sync = new();
    private readonly CancellationTokenSource shutdown = new();
    private Task<SkillRepositoryStats?>? loading, refreshing;
    private CancellationTokenSource? refreshStop;
    private SkillRepositoryStats? memory;
    internal string? Error { get; private set; }
    internal Task<SkillRepositoryStats?> CachedAsync(CancellationToken ct)
    {
        lock (sync) return memory is not null ? Task.FromResult<SkillRepositoryStats?>(memory) :
            (loading ??= Task.Run(ReadAsync, shutdown.Token)).WaitAsync(ct);
    }
    private async Task<SkillRepositoryStats?> ReadAsync()
    {
        foreach (var name in new[] { "repository-stats-cache.json", "repository-stats-cache.backup.json" })
        {
            try
            {
                Interlocked.Increment(ref SkillActivity.DiskReads);
                var path = Path.Combine(directory, name);
                if (!File.Exists(path) || new FileInfo(path).Length > 12 * 1024 * 1024) continue;
                var bundle = JsonSerializer.Deserialize<SkillStatsBundle>(await File.ReadAllBytesAsync(path, shutdown.Token).ConfigureAwait(false), SkillJson.Options);
                if (bundle is not null) return memory = SkillRepositoryStats.Validate(bundle);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { System.Diagnostics.Trace.TraceWarning("Skills repository statistics cache: {0}", ex.GetType().Name); }
        }
        return null;
    }
    internal Task<SkillRepositoryStats?> RefreshAsync(string catalogCommit, bool force, CancellationToken ct)
    {
        lock (sync)
        {
            if (refreshing is null || refreshing.IsCompleted)
            {
                refreshStop?.Dispose(); refreshStop = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
                refreshStop.CancelAfter(TimeSpan.FromSeconds(60)); var token = refreshStop.Token;
                refreshing = Task.Run(() => DownloadAsync(catalogCommit, force, token), token);
                _ = refreshing.ContinueWith(t => System.Diagnostics.Trace.TraceWarning("Skills statistics: {0}", t.Exception?.GetBaseException().GetType().Name),
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
            return refreshing.WaitAsync(ct);
        }
    }
    internal void CancelRefresh() { lock (sync) refreshStop?.Cancel(); }
    private async Task<SkillRepositoryStats?> DownloadAsync(string catalogCommit, bool force, CancellationToken ct)
    {
        var old = await CachedAsync(ct).ConfigureAwait(false);
        if (!force && old is not null && DateTimeOffset.UtcNow - old.Bundle.LastChecked < TimeSpan.FromDays(1) &&
            (old.Bundle.Seed ? old.Bundle.Commit == catalogCommit : old.Bundle.CatalogSeed?.Commit == catalogCommit)) return old;
        try
        {
            var resolved = await transport.GetAsync(new("https://api.github.com/repos/mirbehnam/RtlTerminal-Skills/git/ref/heads/data%2Frepository-stats"),
                64 * 1024, old?.Bundle.Seed == false ? old.Bundle.ETag : null, old?.Bundle.Seed == false ? old.Bundle.LastModified : null, ct).ConfigureAwait(false);
            var commit = resolved.NotModified && old is not null ? old.Bundle.Commit : SkillJson.Parse(resolved.Bytes).GetProperty("object").Text("sha");
            SkillIntegrity.Require(SkillIntegrity.Commit(commit), "Invalid repository statistics commit.");
            SkillRepositoryStats next;
            if (old is not null && !old.Bundle.Seed && commit == old.Bundle.Commit)
                next = SkillRepositoryStats.Validate(old.Bundle with { LastChecked = DateTimeOffset.UtcNow, ETag = resolved.ETag, LastModified = resolved.LastModified });
            else
            {
                var checksums = await transport.GetAsync(SkillCatalogService.Raw(commit, "repository-stats.sha256"), 1024, null, null, ct).ConfigureAwait(false);
                var data = await transport.GetAsync(SkillCatalogService.Raw(commit, "repository-stats.json"), 4 * 1024 * 1024, null, null, ct).ConfigureAwait(false);
                var schema = await transport.GetAsync(SkillCatalogService.Raw(commit, "schemas/repository-stats.schema.json"), 128 * 1024, null, null, ct).ConfigureAwait(false);
                next = SkillRepositoryStats.Validate(new(data.Bytes, schema.Bytes, checksums.Bytes, commit, DateTimeOffset.UtcNow, resolved.ETag, resolved.LastModified));
            }
            next = await SupplementAsync(next, catalogCommit, old, ct).ConfigureAwait(false);
            await PublishAsync(next, ct).ConfigureAwait(false); Error = null; return next;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return old; }
        catch (Exception ex)
        {
            Error = "Repository statistics could not be refreshed";
            System.Diagnostics.Trace.TraceWarning("Skills repository statistics refresh: {0}", ex.GetType().Name);
            if (old is not null)
            {
                var supplemented = await SupplementAsync(old, catalogCommit, old, ct).ConfigureAwait(false);
                if (!ReferenceEquals(old, supplemented))
                    try { await PublishAsync(supplemented, ct).ConfigureAwait(false); }
                    catch (Exception save) when (save is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("Statistics supplement cache: {0}", save.GetType().Name); }
                return supplemented;
            }
        }
        // Validated seed at the already resolved catalog commit, not mutable main.
        // It is optional and is never added to or used to validate the catalog snapshot.
        try
        {
            SkillIntegrity.Require(SkillIntegrity.Commit(catalogCommit), "Invalid statistics seed commit.");
            var data = await transport.GetAsync(SkillCatalogService.Raw(catalogCommit, "repository-stats.json"), 4 * 1024 * 1024, null, null, ct).ConfigureAwait(false);
            var schema = await transport.GetAsync(SkillCatalogService.Raw(catalogCommit, "schemas/repository-stats.schema.json"), 128 * 1024, null, null, ct).ConfigureAwait(false);
            var next = SkillRepositoryStats.Validate(new(data.Bytes, schema.Bytes, null, catalogCommit, DateTimeOffset.UtcNow, Seed: true));
            await PublishAsync(next, ct).ConfigureAwait(false); return next;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return null; }
        catch (Exception ex)
        { System.Diagnostics.Trace.TraceWarning("Skills repository statistics seed unavailable: {0}", ex.GetType().Name); return null; }
    }
    private async Task<SkillRepositoryStats> SupplementAsync(SkillRepositoryStats stats, string catalogCommit, SkillRepositoryStats? old, CancellationToken ct)
    {
        if (stats.Bundle.Seed) return stats;
        try
        {
            var seed = old?.Bundle.CatalogSeed ?? (old?.Bundle.Seed == true ? old.Bundle : null);
            if (seed?.Commit != catalogCommit)
            {
                SkillIntegrity.Require(SkillIntegrity.Commit(catalogCommit), "Invalid statistics seed commit.");
                var data = await transport.GetAsync(SkillCatalogService.Raw(catalogCommit, "repository-stats.json"), 4 * 1024 * 1024, null, null, ct).ConfigureAwait(false);
                var schema = await transport.GetAsync(SkillCatalogService.Raw(catalogCommit, "schemas/repository-stats.schema.json"), 128 * 1024, null, null, ct).ConfigureAwait(false);
                seed = new(data.Bytes, schema.Bytes, null, catalogCommit, DateTimeOffset.UtcNow, Seed: true);
            }
            return SkillRepositoryStats.Validate(stats.Bundle with { CatalogSeed = seed });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return stats; }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Statistics supplement unavailable: {0}", ex.GetType().Name); return stats; }
    }
    private async Task PublishAsync(SkillRepositoryStats stats, CancellationToken ct)
    {
        if (memory is { } previous)
            await SkillStorage.AtomicWriteAsync(Path.Combine(directory, "repository-stats-cache.backup.json"), JsonSerializer.SerializeToUtf8Bytes(previous.Bundle, SkillJson.Options), ct).ConfigureAwait(false);
        await SkillStorage.AtomicWriteAsync(Path.Combine(directory, "repository-stats-cache.json"), JsonSerializer.SerializeToUtf8Bytes(stats.Bundle, SkillJson.Options), ct).ConfigureAwait(false);
        memory = stats;
    }
    public void Dispose() { shutdown.Cancel(); CancelRefresh(); }
}
