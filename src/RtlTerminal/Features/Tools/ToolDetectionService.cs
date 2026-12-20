using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RtlTerminal.AI;

namespace RtlTerminal.Tools;

internal enum ToolState { NotChecked, Installed, NotInstalled, NotRunnable, VersionUnknown, AccessDenied, Unknown, Unsupported }
internal sealed record ToolObservation(DoctorToolProbeResult Result, DateTimeOffset CheckedAt, bool Executed,
    long FileLength = 0, long FileWriteTicks = 0, bool Cached = false, bool Stale = false)
{
    internal ToolState State => Result.AccessDenied ? ToolState.AccessDenied : Result.TimedOut || Result.Error is not null && !Result.Found ? ToolState.Unknown :
        !Result.Found ? ToolState.NotInstalled : !Executed ? ToolState.NotChecked : !Result.Runnable ? ToolState.NotRunnable :
        Result.Version is null ? ToolState.VersionUnknown : ToolState.Installed;
    internal bool Verified => Executed && Result.Found && Result.Runnable;
}

/// <summary>One lazy context-bound detection cache shared by Doctor and Skills; no periodic scans.</summary>
internal sealed class ToolDetectionService
{
    private static readonly Lazy<ToolDetectionService> shared = new(() => new());
    internal static ToolDetectionService Shared => shared.Value;
    internal static void StopIfCreated() { if (shared.IsValueCreated) shared.Value.shutdown.Cancel(); }
    private static long generation;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> revisions = new(StringComparer.Ordinal);
    internal static long Generation => Interlocked.Read(ref generation);
    internal static long Revision(string id) => revisions.GetValueOrDefault(id);
    private readonly DoctorToolProbe probe;
    private readonly string directory;
    private readonly Func<string> pathIdentity;
    private readonly Func<DateTimeOffset> clock;
    private readonly SemaphoreSlim io = new(1, 1), probes = new(2, 2);
    private readonly AsyncSingleFlight<ToolObservation> flights = new();
    private readonly Dictionary<string, ToolObservation> memory = new(StringComparer.Ordinal);
    private bool loaded;
    private readonly CancellationTokenSource shutdown = new();
    internal ToolDetectionService(DoctorToolProbe? probe = null, string? directory = null, Func<string>? pathIdentity = null, Func<DateTimeOffset>? clock = null)
    {
        this.probe = probe ?? new DoctorToolProbe(useSharedCache: false);
        this.directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Cache", "AI", "Tools");
        this.pathIdentity = pathIdentity ?? (() => TerminalCommandEnvironment.PathIdentity(TerminalCommandEnvironment.EffectivePath));
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }
    private string Prefix(string environment) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        "tools-v2|" + environment + "|" + Environment.UserDomainName + "|" + Environment.UserName + "|" + pathIdentity()))) + "|";
    private static bool ValidFile(ToolObservation item)
    {
        if (item.Result.Environment != "Windows" || item.Result.Path is null) return true;
        try
        {
            var file = new FileInfo(item.Result.Path);
            return file.Exists && file.Length == item.FileLength && file.LastWriteTimeUtc.Ticks == item.FileWriteTicks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    private bool Fresh(ToolObservation item) => clock() >= item.CheckedAt && clock() - item.CheckedAt <
        (item.Result.TimedOut || item.Result.AccessDenied || item.Result.Error is not null ? TimeSpan.FromSeconds(20) :
            item.Result.Found ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(2));
    internal async Task<IReadOnlyDictionary<string, ToolObservation>> CachedAsync(string environment, CancellationToken ct)
    {
        await LoadAsync(ct).ConfigureAwait(false);
        var prefix = Prefix(environment);
        await io.WaitAsync(ct).ConfigureAwait(false);
        try { return memory.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(p => p.Key[prefix.Length..], p => p.Value with { Cached = true, Stale = !Fresh(p.Value) || !ValidFile(p.Value) }); }
        finally { io.Release(); }
    }
    internal async Task<ToolObservation> ObserveAsync(string id, string environment, bool execute, CancellationToken ct, bool force = false)
    {
        var definition = ToolRegistry.Find(id);
        id = definition?.Id ?? id;
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z0-9._-]{1,64}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new ArgumentException("Unregistered tool identifier.");
        await LoadAsync(ct).ConfigureAwait(false);
        var key = Prefix(environment) + id;
        await io.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!force && memory.TryGetValue(key, out var cached) && Fresh(cached) && ValidFile(cached) && (!execute || cached.Executed))
                return cached with { Cached = true };
        }
        finally { io.Release(); }
        // A quick locate cannot satisfy an execution request. Same-context probes coalesce.
        return await flights.RunAsync(key + "|" + execute, async token =>
        {
            await probes.WaitAsync(token).ConfigureAwait(false);
            try
            {
                Interlocked.Increment(ref ToolActivity.DetectionProbes);
                using var timing = StartupPerformance.Measure("Tools.Detect." + id);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                DoctorToolProbeResult result;
                try { result = await probe.ProbeAsync(id, environment, execute, null, deadline.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && !shutdown.IsCancellationRequested)
                { result = new(id, definition?.Name ?? id, environment, false, false, null, null, [], TimedOut: true, Error: "Detection timed out."); }
                long length = 0, ticks = 0;
                if (environment == "Windows" && result.Path is not null)
                {
                    try { var file = new FileInfo(result.Path); length = file.Length; ticks = file.LastWriteTimeUtc.Ticks; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning("Tool stamp {0}: {1}", id, ex.GetType().Name); }
                }
                var observed = new ToolObservation(result, clock(), execute, length, ticks);
                await io.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    // A late quick locate must not overwrite an execution verification.
                    if (!memory.TryGetValue(key, out var old) || execute || !old.Executed || !Fresh(old))
                    {
                        if (old is null || old.Result.Found != result.Found || old.Result.Runnable != result.Runnable ||
                            old.Result.Version != result.Version || old.Result.Path != result.Path || old.Executed != execute)
                            revisions.AddOrUpdate(id, 1, (_, value) => value + 1);
                        memory[key] = observed;
                    }
                    while (memory.Count > 256) memory.Remove(memory.MinBy(p => p.Value.CheckedAt).Key);
                    await SaveCoreAsync(token).ConfigureAwait(false);
                }
                finally { io.Release(); }
                return observed;
            }
            finally { probes.Release(); }
        }, ct).ConfigureAwait(false);
    }
    internal async Task<DoctorToolProbeResult> ProbeAsync(string id, string environment, bool execute, string? minimum, CancellationToken ct, bool force = false)
    {
        var result = (await ObserveAsync(id, environment, execute, ct, force).ConfigureAwait(false)).Result;
        return result with { MeetsMinimumVersion = minimum is not null && result.Version is not null ? DoctorToolProbe.CompareVersions(result.Version, minimum) is >= 0 : null };
    }
    internal async Task InvalidateAsync(IEnumerable<string> ids, CancellationToken ct)
    {
        var set = ids.ToHashSet(StringComparer.Ordinal);
        await LoadAsync(ct).ConfigureAwait(false);
        await io.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var key in memory.Keys.Where(k => set.Contains(k[(k.LastIndexOf('|') + 1)..])).ToArray()) memory.Remove(key);
            foreach (var id in set) revisions.AddOrUpdate(id, 1, (_, value) => value + 1);
            Interlocked.Increment(ref generation);
            await SaveCoreAsync(ct).ConfigureAwait(false);
        }
        finally { io.Release(); }
    }
    private async Task LoadAsync(CancellationToken ct)
    {
        await io.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (loaded) return;
            Interlocked.Increment(ref ToolActivity.DetectionReads);
            var path = Path.Combine(directory, "detections.json");
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024)
                {
                    var values = JsonSerializer.Deserialize<Dictionary<string, ToolObservation>>(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
                    if (values is not null) foreach (var pair in values.Take(256))
                        if (pair.Value?.Result is not null && Fresh(pair.Value)) memory[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            { Trace.TraceWarning("Tool detection cache read: {0}", ex.GetType().Name); }
            loaded = true;
        }
        finally { io.Release(); }
    }
    private async Task SaveCoreAsync(CancellationToken ct)
    {
        string? temporary = null;
        try
        {
            Directory.CreateDirectory(directory);
            using var lease = new FileStream(Path.Combine(directory, "write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            var persistent = memory.Where(p => !p.Value.Result.AccessDenied && !p.Value.Result.TimedOut && p.Value.Result.Error is null).ToDictionary();
            await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(persistent), ct).ConfigureAwait(false);
            File.Move(temporary, Path.Combine(directory, "detections.json"), true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning("Tool detection cache write: {0}", ex.GetType().Name); }
        finally
        {
            if (temporary is not null)
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning("Tool cache cleanup: {0}", ex.GetType().Name); }
        }
    }
}
