using System.IO;
using System.Text.Json;

namespace RtlTerminal.AI;

internal sealed class DoctorCache
{
    private static readonly TimeSpan FreshnessWindow = TimeSpan.FromMinutes(5);
    private const int MaxFileBytes = 262144;
    private const int MaxSnapshots = 20;

    private sealed record CachedRemediation(
        string Id,
        DiagnosticRemediationKind Kind,
        string Title,
        string Summary,
        string TargetEnvironment,
        string Impact,
        string? DocsUrl,
        bool RequiresElevation,
        string[]? ManualSteps,
        string[]? InvalidateCheckIds);

    private sealed record CachedResult(
        string Id,
        string CheckId,
        DiagnosticCategory Category,
        string Environment,
        DiagnosticStatus Status,
        string Title,
        string Summary,
        string? Details,
        string? Impact,
        string? AffectedComponent,
        DependencyImportance? Importance,
        DateTimeOffset CheckedAt,
        string? TargetPath,
        string? Version,
        CachedRemediation[]? Remediations);

    private sealed record CachedSnapshot(
        string Environment,
        DiagnosticScanMode Mode,
        DateTimeOffset StartedAt,
        DateTimeOffset CompletedAt,
        bool Cancelled,
        CachedResult[] Results);

    private readonly string cacheFile;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, DiagnosticReportSnapshot> memory = new(StringComparer.Ordinal);
    private bool loaded;

    internal DoctorCache(string? directory = null)
    {
        cacheFile = Path.Combine(
            directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Cache", "AI"),
            "doctor-v2.json");
    }

    internal async Task<DiagnosticReportSnapshot?> GetAsync(string environment, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedLockedAsync(ct).ConfigureAwait(false);
            if (!memory.TryGetValue(environment, out var snapshot)) return null;
            return MarkCachedState(snapshot);
        }
        finally { gate.Release(); }
    }

    internal async Task SaveAsync(DiagnosticReportSnapshot snapshot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(snapshot.Environment) || snapshot.Environment.Length > 128) return;
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedLockedAsync(ct).ConfigureAwait(false);
            memory[snapshot.Environment] = snapshot;
            await WriteLockedAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning("Doctor cache write: {0}", ex.GetType().Name);
        }
        finally { gate.Release(); }
    }

    internal async Task InvalidateEnvironmentAsync(string environment, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedLockedAsync(ct).ConfigureAwait(false);
            if (memory.Remove(environment))
                await WriteLockedAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Doctor cache invalidate: {0}", ex.GetType().Name);
        }
        finally { gate.Release(); }
    }

    private async Task EnsureLoadedLockedAsync(CancellationToken ct)
    {
        if (loaded) return;
        loaded = true;
        Interlocked.Increment(ref AiActivity.CacheReads);
        try
        {
            if (!File.Exists(cacheFile) || new FileInfo(cacheFile).Length > MaxFileBytes) return;
            var raw = await File.ReadAllTextAsync(cacheFile, ct).ConfigureAwait(false);
            var entries = JsonSerializer.Deserialize<CachedSnapshot[]>(raw);
            foreach (var entry in (entries ?? []).Take(MaxSnapshots))
            {
                if (!IsValid(entry)) continue;
                memory[entry.Environment] = FromCached(entry);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { loaded = false; throw; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Doctor cache read: {0}", ex.GetType().Name);
        }
    }

    private async Task WriteLockedAsync(CancellationToken ct)
    {
        var entries = memory.Values
            .OrderByDescending(s => s.CompletedAt)
            .Take(MaxSnapshots)
            .Select(ToCached)
            .ToList();
        var json = JsonSerializer.Serialize(entries);
        while (System.Text.Encoding.UTF8.GetByteCount(json) > MaxFileBytes && entries.Count > 0)
        {
            entries.RemoveAt(entries.Count - 1);
            json = JsonSerializer.Serialize(entries);
        }
        var directory = Path.GetDirectoryName(cacheFile)!;
        Directory.CreateDirectory(directory);
        var temp = cacheFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
            File.Move(temp, cacheFile, true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static DiagnosticReportSnapshot MarkCachedState(DiagnosticReportSnapshot snapshot)
    {
        var now = DateTimeOffset.UtcNow;
        var results = snapshot.Results.Select(r =>
        {
            var stale = r.CheckedAt == default || now - r.CheckedAt >= FreshnessWindow;
            return r with { FromCache = true, IsStale = stale };
        }).ToArray();
        return snapshot with { Results = results };
    }

    private static bool IsValid(CachedSnapshot? snapshot) =>
        snapshot is not null &&
        snapshot.Environment is { Length: > 0 and < 128 } &&
        !snapshot.Environment.Any(char.IsControl) &&
        Enum.IsDefined(snapshot.Mode) &&
        snapshot.Results is { Length: <= 128 } &&
        snapshot.Results.All(r =>
            r is not null &&
            r.Id is { Length: > 0 and < 128 } &&
            r.CheckId is { Length: > 0 and < 128 } &&
            r.Title is { Length: > 0 and < 256 } &&
            r.Summary is { Length: <= 2048 } &&
            Enum.IsDefined(r.Category) &&
            Enum.IsDefined(r.Status) &&
            (r.Importance is null || Enum.IsDefined(r.Importance.Value)));

    private static DiagnosticReportSnapshot FromCached(CachedSnapshot cached) => new(
        cached.Environment,
        cached.Mode,
        cached.StartedAt,
        cached.CompletedAt,
        cached.Cancelled,
        cached.Results.Select(r => new DiagnosticResult(
            r.Id,
            r.CheckId,
            r.Category,
            r.Environment,
            r.Status,
            r.Title,
            r.Summary,
            r.Details,
            r.Impact,
            r.AffectedComponent,
            r.Importance,
            r.CheckedAt,
            FromCache: true,
            IsStale: DateTimeOffset.UtcNow - r.CheckedAt >= FreshnessWindow,
            r.TargetPath,
            r.Version,
            (r.Remediations ?? [])
                .Where(rem => rem.Kind is DiagnosticRemediationKind.ManualSteps or DiagnosticRemediationKind.Documentation)
                .Select(rem => new DiagnosticRemediation(
                    rem.Id, rem.Kind, rem.Title, rem.Summary, rem.TargetEnvironment, rem.Impact,
                    rem.DocsUrl, rem.RequiresElevation, rem.ManualSteps, rem.InvalidateCheckIds))
                .ToArray()))
        .ToArray());

    private static CachedSnapshot ToCached(DiagnosticReportSnapshot snapshot) => new(
        snapshot.Environment,
        snapshot.Mode,
        snapshot.StartedAt,
        snapshot.CompletedAt,
        snapshot.Cancelled,
        snapshot.Results.Select(r => new CachedResult(
            r.Id,
            r.CheckId,
            r.Category,
            r.Environment,
            r.Status,
            r.Title,
            r.Summary,
            DoctorPrivacy.Sanitize(r.Details),
            r.Impact,
            r.AffectedComponent,
            r.Importance,
            r.CheckedAt,
            DoctorPrivacy.SanitizePathForCache(r.TargetPath),
            r.Version,
            (r.Remediations ?? [])
                .Where(rem => rem.Kind is DiagnosticRemediationKind.ManualSteps or DiagnosticRemediationKind.Documentation)
                .Select(rem => new CachedRemediation(
                    rem.Id, rem.Kind, rem.Title, rem.Summary, rem.TargetEnvironment, rem.Impact,
                    rem.DocsUrl, rem.RequiresElevation, rem.ManualSteps, rem.InvalidateCheckIds))
                .ToArray()))
        .ToArray());
}
