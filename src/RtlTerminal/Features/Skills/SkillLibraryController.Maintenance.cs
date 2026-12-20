using System.Text;
using System.Text.Json;

namespace RtlTerminal.Skills;

internal sealed partial class SkillLibraryController
{
    private readonly Dictionary<string, (Task<bool> Task, DateTimeOffset At)> packStatusChecks = [];
    private readonly SkillPackStatusCache packStatusCache;
    private readonly Func<CancellationToken, Task> waitForMaintenance;
    private Task? maintenance;
    internal long PackStatusVersion { get; private set; }
    internal string? MaintenanceProject { get; set; }
    internal Task? MaintenanceCompletion => maintenance;
    private static string InventoryIdentity(IEnumerable<SkillInstallRecord> records) => string.Join("|", records.OrderBy(r => r.InstallationId, StringComparer.Ordinal)
        .Select(r => r.InstallationId + r.State + r.ContentId + r.Revision + r.Destination + r.AgentId + r.Scope + r.OwnerId + r.UpdateBackupId));
    internal string PackStatusKey(JsonElement pack, string? project) => SkillIntegrity.Hash(Encoding.UTF8.GetBytes(pack.Text("id") + "|" + project?.ToUpperInvariant())) + "." + SkillIntegrity.Hash(Encoding.UTF8.GetBytes(
        "pack-status-v1|" + string.Join("|", pack.Array("skills").Select(i => i.GetString()).Order(StringComparer.Ordinal)) + "|" + project?.ToUpperInvariant() + "|" + pack.Text("id") + "|" +
        InventoryIdentity(Installed.Where(r => pack.Array("skills").Any(id => id.GetString() == r.SkillId))) + "|" +
        string.Join("|", pack.Array("skills").Select(id => Catalog?.Skills.FirstOrDefault(e => e.Id == id.GetString())).OfType<SkillEntry>()
            .SelectMany(e => UniversalTargets(e, null).Concat(project is null ? [] : UniversalTargets(e, project)))
            .Select(t => t.AgentId + t.Root).Distinct().Order(StringComparer.Ordinal))))[7..];
    internal bool CachedPackInstalled(JsonElement pack, string? project) => packStatusCache.Installed(PackStatusKey(pack, project));
    internal Task<bool> IsPackInstalledAsync(JsonElement pack, string? project, bool force = false)
    {
        var key = PackStatusKey(pack, project);
        if (packStatusChecks.TryGetValue(key, out var previous) && (!previous.Task.IsCompleted ||
            !force && DateTimeOffset.UtcNow - previous.At < (previous.Task.IsCompletedSuccessfully ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(20)))) return previous.Task;
        var work = CheckAndCachePackAsync(pack, project, key);
        packStatusChecks[key] = (work, DateTimeOffset.UtcNow);
        if (packStatusChecks.Count > 256)
            foreach (var old in packStatusChecks.Where(p => p.Value.Task.IsCompleted && p.Key != key).OrderBy(p => p.Value.At).Take(packStatusChecks.Count - 256).Select(p => p.Key).ToArray()) packStatusChecks.Remove(old);
        return work;
    }
    private async Task<bool> CheckAndCachePackAsync(JsonElement pack, string? project, string key)
    {
        // Yield before completing: Notify may render a badge which joins this check.
        await Task.Yield();
        var installed = await VerifyPackInstalledAsync(pack, project);
        if (disposed || key != PackStatusKey(pack, project)) return installed;
        var changed = false;
        try
        {
            if (installed || packStatusCache.HasGroup(key))
                changed = await packStatusCache.SetAsync(key, installed, Token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack status cache write: {0}", ex.GetType().Name); }
        if (changed) { PackStatusVersion++; Notify(); }
        return installed;
    }
    internal async Task RevalidatePacksAsync(string? project = null)
    {
        if (Catalog is not { } current || Mutating || disposed) return;
        foreach (var pack in current.Packs)
        {
            Token.ThrowIfCancellationRequested();
            try { await IsPackInstalledAsync(pack, project, force: true); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack background verification: {0}", ex.GetType().Name); }
        }
    }
    internal async Task MaintainAsync()
    {
        if (disposed || Busy || Mutating) return;
        await RefreshAsync(false);
        if (disposed || Mutating) return;
        await ReadInstalledAsync();
        await CheckSkillUpdatesAsync();
        await RevalidatePacksAsync(MaintenanceProject);
    }
    private async Task MaintainLoopAsync()
    {
        try
        {
            while (!Token.IsCancellationRequested)
            {
                await waitForMaintenance(Token);
                try { await MaintainAsync(); }
                catch (OperationCanceledException) when (Token.IsCancellationRequested) { break; }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skills hourly maintenance: {0}", ex.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (Token.IsCancellationRequested) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skills maintenance scheduler: {0}", ex.GetType().Name); }
    }
}
