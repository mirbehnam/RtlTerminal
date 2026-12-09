using System.IO;
using RtlTerminal.AI;

namespace RtlTerminal.Skills;

internal sealed class SkillLibraryController : IDisposable
{
    private readonly SkillCatalogService catalog;
    private readonly IDisposable lease;
    private readonly SkillHttpTransport? ownedTransport;
    private readonly SkillInstallService installs;
    private readonly CancellationTokenSource lifetime = new();
    internal CancellationToken Token => lifetime.Token;
    internal SkillCatalog? Catalog { get; private set; }
    internal SkillInstallRecord[] Installed { get; private set; } = [];
    internal SkillTarget[] Targets { get; private set; } = [];
    internal bool Busy { get; private set; }
    internal bool Mutating { get; private set; }
    internal string Status { get; private set; } = "Loading skill catalog...";
    internal string? Error { get; private set; }
    internal string? Progress { get; private set; }
    internal event Action? Changed;
    private bool disposed;
    private CancellationTokenSource? refreshWait;
    internal bool CanCancelRefresh => refreshWait is not null;
    internal DateTimeOffset? LastErrorAt { get; private set; }
    internal SkillLibraryController(SkillCatalogService? service = null, SkillInstallService? installs = null)
    {
        catalog = service ?? SkillCatalogService.Shared; lease = catalog.Acquire();
        if (installs is null) { ownedTransport = new(); this.installs = new(ownedTransport); } else this.installs = installs;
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
            Catalog = await Task.Run(() => catalog.CachedAsync(Token), Token);
            if (disposed) return;
            if (Catalog is not null) { Status = "Cached catalog"; Notify(); }
            await ReadInstalledAsync();
            if (Catalog is null || Catalog.NeedsAutomaticRefresh) await RefreshAsync();
            else Notify();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
    }
    internal async Task RefreshAsync()
    {
        if (Busy || disposed) return; Busy = true; Error = null;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(Token); refreshWait = waiting; Notify();
        try { var result = await catalog.RefreshAsync(waiting.Token); if (!disposed) { Catalog = result; Status = "Catalog verified"; } }
        catch (OperationCanceledException) { if (!disposed) Status = "Cancelled"; }
        catch (Exception ex) { Fail(ex); Status = Catalog is null ? "Catalog unavailable" : "Showing the cached catalog"; }
        finally { refreshWait = null; Busy = false; Notify(); }
    }
    internal void CancelRefresh() { refreshWait?.Cancel(); catalog.CancelIfSoleConsumer(); }
    internal async Task ReadInstalledAsync()
    {
        try { var result = await Task.Run(() => installs.ReadAsync(Token), Token); if (!disposed) Installed = result; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        Notify();
    }
    internal async Task CheckAgentsAsync()
    {
        if (Busy) return; Busy = true; Notify();
        try
        {
            var manager = AgentManager.Shared;
            await Task.Run(() => manager.RefreshLocalAsync(true, Token), Token);
            if (disposed) return;
            Targets = manager.MemorySnapshot.Where(s => s.Environment == "Windows" && s.Installations.Any(i => i.Runnable))
                .Select(s => installs.Target(s.Id)).OfType<SkillTarget>().ToArray();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Fail(ex); }
        finally { Busy = false; Notify(); }
    }
    internal async Task InstallAsync(SkillEntry entry, SkillTarget target)
    {
        if (Mutating || Catalog is null) return;
        Mutating = true; Error = null; Notify();
        try
        {
            // Revalidate the selected agent on explicit install; never launch it.
            var snapshot = await Task.Run(() => AgentManager.Shared.DetectAsync(target.AgentId, "Windows", null, Token), Token);
            SkillIntegrity.Require(snapshot.Installations.Any(i => i.Runnable && File.Exists(i.Path)), "The selected agent could not be verified.");
            var progress = new Progress<string>(text => { if (!disposed) { Progress = text; Notify(); } });
            await Task.Run(() => installs.InstallAsync(entry, target, Catalog.Version, Token, progress), Token);
            Status = "Skill installed — bytes verified";
            await ReadInstalledAsync();
        }
        catch (OperationCanceledException) { Status = "Cancelled"; }
        catch (Exception ex) { Fail(ex); }
        finally { Mutating = false; Progress = null; Notify(); }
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
