using System.IO;
using RtlTerminal.AI;

namespace RtlTerminal.Skills;

internal sealed partial class SkillLibraryController : IDisposable
{
    private readonly SkillCatalogService catalog;
    private readonly IDisposable lease;
    private readonly SkillHttpTransport? ownedTransport;
    private readonly SkillInstallService installs;
    private readonly Func<string, CancellationToken, Task<bool>> verifyAgent;
    private readonly CancellationTokenSource lifetime = new();
    internal CancellationToken Token => lifetime.Token;
    internal TerminalCommandHost? CommandHost { get; set; }
    internal void SetDownloadProgress(IProgress<Downloads.DownloadProgress>? progress) { if (ownedTransport is not null) ownedTransport.Progress = progress; }
    internal SkillCatalog? Catalog { get; private set; }
    internal SkillRepositoryStats? RepositoryStats { get; private set; }
    internal string? StatisticsError => catalog.RepositoryStats.Error;
    internal SkillInstallRecord[] Installed { get; private set; } = [];
    internal SkillTarget[] Targets { get; private set; } = [];
    internal SkillTarget[] UniversalTargets(SkillEntry entry, string? project) => installs.UniversalTargets(entry, project);
    internal SkillInstallRecord[] AllInstalledFor(SkillEntry entry) => Installed.Where(r => r.SkillId == entry.Id && r.SourceIdentity == entry.SourceIdentity).ToArray();
    private readonly SemaphoreSlim verificationSlots = new(2, 2);
    internal async Task VerifyInstallationAsync(SkillInstallRecord record)
    {
        await verificationSlots.WaitAsync(Token);
        try { await Task.Run(() => installs.VerifyAsync(record, Token), Token); }
        finally { verificationSlots.Release(); }
    }
    internal SkillTarget? ProjectTarget(string agent, string project) => installs.Target(agent, project);
    internal SkillInstallRecord[] InstalledFor(SkillEntry entry, string? project) => Installed.Where(r => r.SkillId == entry.Id && r.State == "Installed" &&
        (r.Scope == "User" || string.Equals(r.ProjectDirectory, project, StringComparison.OrdinalIgnoreCase))).ToArray();
    internal readonly Dictionary<string, SkillRequirementResult[]> Requirements = [];
    private readonly HashSet<string> checkingRequirements = [];
    private readonly Dictionary<string, (DateTimeOffset At, string Fingerprint)> requirementCache = [];
    private bool checkingAgents;
    private readonly SkillRequirementService requirements = new();
    internal bool Busy { get; private set; }
    internal bool CheckingStatistics { get; private set; }
    internal bool Mutating { get; private set; }
    internal string Status { get; private set; } = "Loading skill catalog...";
    internal string? Error { get; private set; }
    internal string? Progress { get; private set; }
    internal event Action? Changed;
    private bool disposed;
    private CancellationTokenSource? refreshWait;
    internal bool CanCancelRefresh => refreshWait is not null;
    internal DateTimeOffset? LastErrorAt { get; private set; }
    internal SkillLibraryController(SkillCatalogService? service = null, SkillInstallService? installs = null, Func<string, CancellationToken, Task<bool>>? verifyAgent = null,
        Func<CancellationToken, Task>? waitForMaintenance = null)
    {
        catalog = service ?? SkillCatalogService.Shared; lease = catalog.Acquire();
        if (installs is null) { ownedTransport = new(); this.installs = new(ownedTransport); } else this.installs = installs;
        packStatusCache = new(this.installs.PackStatusCachePath);
        this.waitForMaintenance = waitForMaintenance ?? (ct => Task.Delay(TimeSpan.FromHours(1), ct));
        this.verifyAgent = verifyAgent ?? (async (id, ct) =>
        {
            var snapshot = AgentManager.Shared.MemorySnapshot.FirstOrDefault(s => s.Id == id && s.Environment == "Windows" && DateTimeOffset.UtcNow - s.Checked < TimeSpan.FromMinutes(5));
            snapshot ??= await AgentManager.Shared.DetectAsync(id, "Windows", null, ct).ConfigureAwait(false);
            return snapshot.Installations.Any(i => i.Runnable && File.Exists(i.Path));
        });
    }
    private void Notify()
    {
        if (disposed) return;
        foreach (var callback in Changed?.GetInvocationList() ?? [])
            try { ((Action)callback)(); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skills view observer: {0}", ex.GetType().Name); }
    }
    internal async Task LoadAsync()
    {
        using var span = StartupPerformance.Measure("Skills.FirstOpen");
        try
        {
            await Task.Run(() => packStatusCache.LoadAsync(Token), Token);
            var cachedCatalog = await Task.Run(() => catalog.CachedAsync(Token), Token);
            await ReadInstalledAsync();
            if (disposed) return;
            Catalog = cachedCatalog;
            if (Catalog is not null) { Status = "Cached catalog"; Notify(); }
            RepositoryStats = await catalog.RepositoryStats.CachedAsync(Token); Notify();
            if (Catalog is null || Catalog.NeedsAutomaticRefresh) await RefreshAsync(false);
            else { Notify(); await LoadRepositoryStatsAsync(false); }
            await RevalidatePacksAsync(MaintenanceProject);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        finally { if (!disposed) maintenance ??= MaintainLoopAsync(); }
    }
    internal Task RefreshAsync() => RefreshAsync(true);
    private async Task RefreshAsync(bool forceStatistics)
    {
        if (Busy || disposed) return; Busy = true; Error = null;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(Token); refreshWait = waiting; Notify();
        try
        {
            var result = await catalog.RefreshAsync(waiting.Token);
            if (!disposed)
            {
                if (Catalog?.ContentId != result.ContentId) { Requirements.Clear(); requirementCache.Clear(); }
                Catalog = result; Status = "Catalog verified"; catalogOffline = false;
                Notify();
                await LoadRepositoryStatsAsync(forceStatistics);
            }
        }
        catch (OperationCanceledException) { if (!disposed) Status = "Cancelled"; }
        catch (Exception ex) { catalogOffline = true; Fail(ex); Status = Catalog is null ? "Catalog unavailable" : "Showing the cached catalog"; }
        finally { refreshWait = null; Busy = false; Notify(); }
    }
    internal void CancelRefresh() { refreshWait?.Cancel(); catalog.CancelIfSoleConsumer(); }
    private async Task LoadRepositoryStatsAsync(bool force)
    {
        if (Catalog is null || disposed) return;
        CheckingStatistics = true; Notify();
        try
        {
            var result = await catalog.RepositoryStats.RefreshAsync(Catalog.Bundle.Commit, force, refreshWait?.Token ?? Token);
            if (!disposed) RepositoryStats = result;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skills statistics boundary: {0}", ex.GetType().Name); }
        finally { CheckingStatistics = false; Notify(); }
    }
    internal async Task ReadInstalledAsync()
    {
        try
        {
            var result = await Task.Run(async () =>
            {
                try { await installs.RecoverUpdatesAsync(Token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The inventory remains inspectable even when recovery needs review.
                    return (await installs.ReadAsync(Token), ex);
                }
                return (await installs.ReadAsync(Token), (Exception?)null);
            }, Token);
            if (!disposed && InventoryIdentity(result.Item1) != InventoryIdentity(Installed)) Installed = result.Item1;
            if (result.Item2 is { } recoveryError) Fail(recoveryError);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        Notify();
    }
    internal async Task CheckAgentsAsync(CancellationToken cancellation = default)
    {
        if (checkingAgents || disposed) return; checkingAgents = true; Notify();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, cancellation);
        try
        {
            var manager = AgentManager.Shared;
            await Task.Run(() => manager.RefreshLocalAsync(false, stop.Token), stop.Token);
            if (disposed) return;
            Targets = manager.MemorySnapshot.Where(s => s.Environment == "Windows" && s.Installations.Any(i => i.Runnable))
                .Select(s => installs.Target(s.Id)).OfType<SkillTarget>().ToArray();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        finally { checkingAgents = false; Notify(); }
    }
    internal Task InstallAsync(SkillEntry entry, SkillTarget target) => InstallManyAsync(entry, [target]);
    internal async Task<SkillTargetResult[]> InstallManyAsync(SkillEntry entry, IReadOnlyList<SkillTarget> selected, CancellationToken cancellation = default)
    {
        if (Mutating || Catalog is null) return [];
        var validatedCatalog = Catalog;
        if (entry.LocalProfile is not null && !validatedCatalog.Skills.Any(s => ReferenceEquals(s, entry)))
            throw new InvalidOperationException(UiText.Get("Catalog changed. Reopen this skill to review its requirements."));
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(Token, cancellation);
        var operationToken = operation.Token;
        var results = new List<SkillTargetResult>();
        // One pinned skill (bounded to 64 MiB), shared only for this batch.
        var verifiedContent = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Mutating = true; Error = null; Notify();
        try
        {
            results.AddRange(await InstallTargetsAsync(entry, selected, validatedCatalog.Version, operationToken, verifiedContent));
            if (results.Count > 0 && results.All(r => r.Success)) Status = "Skill installed — bytes verified";
        }
        catch (OperationCanceledException) { Status = "Cancelled"; }
        catch (Exception ex) { Fail(ex); }
        finally { Mutating = false; Progress = null; Notify(); }
        return results.ToArray();
    }

    private async Task<SkillTargetResult[]> InstallTargetsAsync(SkillEntry entry, IReadOnlyList<SkillTarget> selected,
        string version, CancellationToken ct, Dictionary<string, byte[]> verifiedContent, bool retainOlder = false, IReadOnlySet<string>? preservePaths = null)
    {
        var results = new List<SkillTargetResult>();
        Installed = await installs.ReadAsync(ct);
        foreach (var target in selected)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var existing = Installed.FirstOrDefault(r => r.AgentId == target.AgentId && r.SkillId == entry.Id &&
                    r.SourceIdentity == entry.SourceIdentity && (retainOlder || r.ContentId == entry.ContentId && r.Revision == entry.Revision) &&
                    string.Equals(r.Destination, Path.Combine(target.Root, entry.Name), StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    if (retainOlder && !Directory.Exists(existing.Destination) && !File.Exists(existing.Destination))
                    {
                        await installs.ForgetMissingAsync(existing, ct);
                        Installed = await installs.ReadAsync(ct);
                        existing = null;
                    }
                }
                if (existing is not null)
                {
                    await Task.Run(() => installs.VerifyAsync(existing, ct), ct);
                    results.Add(new(target, true, "Already installed")); continue;
                }
                var progress = new Progress<string>(text => { if (!disposed) { Progress = target.AgentName + " · " + text; Notify(); } });
                await Task.Run(() => installs.InstallAsync(entry, target, version, ct, progress, verifiedContent,
                    preserveExisting: preservePaths?.Contains(Path.Combine(target.Root, entry.Name)) == true), ct);
                results.Add(new(target, true, "Skill installed — bytes verified"));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Fail(ex);
                results.Add(new(target, false, ex is UnauthorizedAccessException ? "Access denied to installation destination" :
                    ex is IOException or InvalidDataException or NotSupportedException ? ex.Message : Error!));
            }
            Installed = await installs.ReadAsync(ct);
        }
        return results.ToArray();
    }
    internal async Task CheckRequirementsAsync(SkillEntry entry, string? project)
    {
        var key = entry.Id + "|" + project;
        if (!checkingRequirements.Add(key)) return;
        try
        {
            var fingerprint = await Task.Run(() => requirements.ContextFingerprintAsync(entry, project, Token), Token);
            if (Requirements.ContainsKey(key) && requirementCache.TryGetValue(key, out var cached) &&
                cached.Fingerprint == fingerprint && DateTimeOffset.UtcNow - cached.At < TimeSpan.FromMinutes(2)) return;
            var result = await Task.Run(() => requirements.CheckAsync(entry, project, Token), Token);
            if (!disposed)
            {
                Requirements[key] = result;
                requirementCache[key] = (DateTimeOffset.UtcNow, fingerprint);
                while (requirementCache.Count > 256)
                {
                    var oldest = requirementCache.MinBy(p => p.Value.At).Key;
                    requirementCache.Remove(oldest); Requirements.Remove(oldest);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        finally { checkingRequirements.Remove(key); Notify(); }
    }
    internal async Task RemoveManyAsync(IEnumerable<SkillInstallRecord> records)
    {
        var selected = records.ToArray();
        foreach (var record in selected) await RemoveAsync(record);
        var failed = selected.Any(r => Installed.Any(i => i.InstallationId == r.InstallationId));
        Status = failed ? "Partial uninstall" : "Managed skill removed";
        if (failed) Error = "Some managed destinations could not be removed. Modified files remain protected.";
        Notify();
    }
    internal async Task RemoveAsync(SkillInstallRecord record)
    {
        if (Mutating) return; Mutating = true; Error = null; Notify();
        try { await Task.Run(() => installs.RemoveAsync(record, Token), Token); Status = "Managed skill removed"; await ReadInstalledAsync(); }
        catch (OperationCanceledException) { Status = "Cancelled"; }
        catch (Exception ex) { Fail(ex); }
        finally { Mutating = false; Notify(); }
    }
    internal async Task ClearCacheAsync()
    {
        if (Busy) return; Busy = true; Notify();
        try { await Task.Run(() => catalog.ClearCacheAsync(Token), Token); Catalog = null; Status = "Catalog cache cleared — installed skills are unchanged"; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        finally { Busy = false; Notify(); }
    }
    internal void Fail(Exception ex)
    {
        LastErrorAt = DateTimeOffset.UtcNow;
        System.Diagnostics.Trace.TraceWarning("Skill Library: {0}", ex.GetType().Name);
        Error = ex is InvalidDataException or IOException or NotSupportedException ? ex.Message : "Skill Library could not complete this operation. Retry or reopen this tab.";
        Notify();
    }
    public void Dispose() { if (disposed) return; disposed = true; lifetime.Cancel(); lease.Dispose(); ownedTransport?.Dispose(); Changed = null; }
}
internal sealed record SkillTargetResult(SkillTarget Target, bool Success, string Message);
