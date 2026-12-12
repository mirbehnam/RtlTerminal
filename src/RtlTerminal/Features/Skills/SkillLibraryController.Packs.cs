using System.IO;
using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal sealed partial class SkillLibraryController
{
    private async Task<bool> VerifyPackInstalledAsync(System.Text.Json.JsonElement pack, string? project)
    {
        var catalog = Catalog;
        if (catalog is null || Installed.Length == 0) return false;
        var records = Installed.Where(r => r.State == "Installed").ToLookup(r => (r.SkillId, r.SourceIdentity));
        async Task<bool> HasScopeAsync(SkillEntry entry, string? directory)
        {
            var targets = UniversalTargets(entry, directory);
            var matches = targets.Select(t => records[(entry.Id, entry.SourceIdentity)].FirstOrDefault(r =>
                r.AgentId == t.AgentId && r.Scope == t.Scope &&
                string.Equals(r.Destination, Path.Combine(t.Root, entry.Name), StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length == 0 || matches.Any(r => r is null)) return false;
            try
            {
                foreach (var record in matches) await VerifyInstallationAsync(record!);
                return true;
            }
            catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or DirectoryNotFoundException or InvalidOperationException) { return false; }
        }
        var ids = pack.Array("skills");
        foreach (var id in ids)
        {
            var entry = catalog.Skills.FirstOrDefault(e => e.Id == id.GetString());
            if (entry is null || !await HasScopeAsync(entry, null) &&
                (project is null || !await HasScopeAsync(entry, project))) return false;
        }
        return ids.Length > 0;
    }

    internal async Task<SkillPackPlan> PreviewPackAsync(string packId, string? project, CancellationToken cancellation,
        SkillPackDependencies? dependencies = null, bool filesOnly = false)
    {
        var snapshot = Catalog ?? throw new InvalidOperationException("Catalog unavailable");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, cancellation);
        var ct = stop.Token;
        dependencies ??= new();
        var result = await Task.Run(async () =>
        {
            if (project is not null && ProjectTarget("shared", project) is null)
                throw new NotSupportedException("Choose a valid Windows project directory");
            if (project is not null && !Directory.Exists(project)) throw new DirectoryNotFoundException("Project directory is unavailable");
            var pack = snapshot.Packs.Single(p => p.Text("id") == packId);
            var records = await installs.ReadAsync(ct).ConfigureAwait(false);
            var items = new List<PackSkill>();
            foreach (var id in pack.Array("skills").Select(i => i.GetString()!).Distinct(StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                var entry = snapshot.Skills.Single(s => s.Id == id);
                var targets = new List<PackTarget>();
                if (project is not null)
                {
                    var global = new List<PackTarget>();
                    foreach (var target in UniversalTargets(entry, null))
                        global.Add(await InspectAsync(target).ConfigureAwait(false));
                    if (global.Count > 0 && global.All(t => t.Existing is not null && t.Error is null))
                    {
                        items.Add(new(entry, global.ToArray(), null, []));
                        continue;
                    }
                }
                foreach (var target in UniversalTargets(entry, project))
                    targets.Add(await InspectAsync(target).ConfigureAwait(false));

                async Task<PackTarget> InspectAsync(SkillTarget target)
                {
                    var path = Path.Combine(target.Root, entry.Name);
                    var record = records.FirstOrDefault(r => r.SkillId == entry.Id && r.SourceIdentity == entry.SourceIdentity &&
                        r.AgentId == target.AgentId && r.Scope == target.Scope &&
                        string.Equals(r.Destination, path, StringComparison.OrdinalIgnoreCase));
                    string? error = null;
                    try
                    {
                        if (record is not null && Directory.Exists(path)) await installs.VerifyAsync(record, ct).ConfigureAwait(false);
                        else if (record is not null && !File.Exists(path)) record = null;
                        else if (Directory.Exists(path) || File.Exists(path)) error = "Existing files require review";
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack destination check: {0}", ex.GetType().Name); error = "Existing files require review"; }
                    if (record is null && Directory.Exists(path) && error == "Existing files require review")
                        return new(target, null, null, PreserveExisting: true);
                    return new(target, record, error);
                }
                items.Add(new(entry, targets.ToArray(), SkillInstallService.BlockReason(entry) ??
                    (targets.Count == 0 ? "No supported installation destinations" : null), []));
            }
            var required = SkillPackDependencies.Collect(items, project);
            for (var i = 0; i < required.Length; i++)
            {
                try { required[i] = await dependencies.CheckAsync(required[i], project, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack dependency check {0}: {1}", required[i].Id, ex.GetType().Name);
                    required[i] = required[i] with { State = SkillRequirementState.Unknown, Detail = "Could not verify this requirement" }; }
            }
            return new SkillPackPlan(snapshot.ContentId, snapshot.Version, packId, pack.Text("name"), project,
                items.Select(s => s with { Requirements = required.Where(d => d.NeededBy.Contains(s.Entry.Id)).Select(d => d.Key).ToArray() }).ToArray(), required) { FilesOnly = filesOnly };
        }, ct);
        if (Catalog?.ContentId != snapshot.ContentId) throw new InvalidOperationException("Catalog changed. Reopen this skill to review its requirements.");
        return result;
    }

    internal async Task<PackInstallResult> InstallPackAsync(SkillPackPlan plan, IProgress<PackInstallProgress>? progress,
        CancellationToken cancellation, SkillPackDependencies? dependencies = null)
    {
        if (Mutating || Busy) throw new InvalidOperationException("Another installation is running");
        var snapshot = Catalog ?? throw new InvalidOperationException("Catalog unavailable");
        if (snapshot.ContentId != plan.CatalogId || plan.Skills.Any(s => !snapshot.Skills.Any(e => ReferenceEquals(e, s.Entry))))
            throw new InvalidOperationException("Catalog changed. Reopen this skill to review its requirements.");
        dependencies ??= new();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, cancellation);
        var ct = stop.Token;
        var results = new List<PackSkillResult>();
        var toolsReady = new Dictionary<string, bool>(StringComparer.Ordinal);
        var packagesDone = new HashSet<string>(StringComparer.Ordinal);
        var total = plan.Skills.Length + (plan.FilesOnly ? 0 : plan.Dependencies.Length);
        var completed = 0;
        var cancelled = false;
        Mutating = true; Error = null; Notify();
        void Report(string key, string stage, string? detail = null) =>
            progress?.Report(new(key, stage, completed, total, detail));
        SetDownloadProgress(new Progress<Downloads.DownloadProgress>(p =>
            progress?.Report(new("", p.Stage, completed, total, Download: p))));
        try
        {
            foreach (var dependency in plan.FilesOnly ? [] : plan.Dependencies)
            {
                ct.ThrowIfCancellationRequested();
                Report("tool:" + dependency.Key, "Checking requirements...");
                var okay = false;
                string? detail = null;
                try
                {
                    var checkedTool = await dependencies.CheckAsync(dependency, plan.Project, ct);
                    okay = checkedTool.State == SkillRequirementState.Passed;
                    if (!okay)
                    {
                        if (packagesDone.Add(dependency.PackageIdentity))
                        {
                            Report("tool:" + dependency.Key, "Installing");
                            var host = CommandHost ?? ((_, _) => throw new NotSupportedException("Terminal command hosting is unavailable."));
                            okay = await dependencies.InstallAsync(checkedTool, plan.Project, host,
                                new Progress<ToolOperationProgress>(p => progress?.Report(new("tool:" + dependency.Key, p.Stage, completed, total, Download: p.Download))), ct);
                        }
                        else okay = (await dependencies.CheckAsync(dependency, plan.Project, ct)).State == SkillRequirementState.Passed;
                    }
                    detail = checkedTool.Detail;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack dependency {0}: {1}", dependency.Id, ex.GetType().Name); detail = ex.Message; }
                toolsReady[dependency.Key] = okay; completed++;
                Report("tool:" + dependency.Key, okay ? "Installed" : "Failed", detail);
            }
            // Each skill gets one bounded content cache, shared across all its agent roots.
            foreach (var item in plan.Skills)
            {
                ct.ThrowIfCancellationRequested();
                var key = "skill:" + item.Entry.Id;
                Report(key, "Installing");
                var targets = Array.Empty<SkillTargetResult>();
                var error = item.Installed ? null : item.Error;
                if (!plan.FilesOnly && !item.Installed && item.Requirements.Any(k => !toolsReady.GetValueOrDefault(k)))
                    error ??= "Required tools could not be verified";
                if (item.Installed)
                {
                    // A preview can skip a different scope. Never write into that scope if the
                    // installation disappeared while the confirmation window was open.
                    var records = await installs.ReadAsync(ct);
                    var verified = new List<SkillTargetResult>();
                    foreach (var target in item.Targets)
                    {
                        try
                        {
                            var record = records.Single(r => r.InstallationId == target.Existing!.InstallationId);
                            await Task.Run(() => installs.VerifyAsync(record, ct), ct);
                            verified.Add(new(target.Target, true, "Already installed"));
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Trace.TraceWarning("Pack installation changed: {0}", ex.GetType().Name);
                            verified.Add(new(target.Target, false, "Existing files require review"));
                            error = "Existing files require review";
                        }
                    }
                    targets = verified.ToArray();
                }
                else if (error is null)
                {
                    targets = await InstallTargetsAsync(item.Entry, item.Targets.Select(t => t.Target).ToArray(),
                        plan.CatalogVersion, ct, new(StringComparer.Ordinal), retainOlder: true,
                        preservePaths: item.Targets.Where(t => t.PreserveExisting).Select(t => Path.Combine(t.Target.Root, item.Entry.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase));
                    if (targets.Length == 0 || targets.Any(t => !t.Success)) error = "Some installations could not be completed";
                }
                completed++;
                var success = error is null && targets.Length > 0 && targets.All(t => t.Success);
                var already = success && targets.All(t => t.Message == "Already installed");
                results.Add(new(item.Entry.Id, success, already, error ?? (already ? "Already installed" : "Installed"), targets));
                Report(key, success ? already ? "Already installed" : "Installed" : targets.Any(t => t.Success) ? "Partial installation" : "Failed", error);
            }
            Status = results.All(r => r.Success) ? "Pack installed" : "Pack partially installed";
        }
        catch (OperationCanceledException) { cancelled = true; Status = "Cancelled"; }
        finally
        {
            foreach (var item in plan.Skills) { Requirements.Remove(item.Entry.Id + "|" + plan.Project); requirementCache.Remove(item.Entry.Id + "|" + plan.Project); }
            try { Installed = await installs.ReadAsync(CancellationToken.None); }
            catch (Exception ex) { Fail(ex); }
            SetDownloadProgress(null); Mutating = false; Progress = null; Notify();
        }
        return new(results.ToArray(), cancelled);
    }
}
