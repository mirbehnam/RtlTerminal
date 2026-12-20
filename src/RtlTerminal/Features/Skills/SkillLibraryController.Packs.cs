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
        SkillPackDependencies? dependencies = null, bool filesOnly = false, bool forceRequirements = false)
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
                        if (record is not null && Directory.Exists(path)) await installs.InspectOwnershipAsync(record, ct).ConfigureAwait(false);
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
            using var checkBudget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            checkBudget.CancelAfter(TimeSpan.FromSeconds(10));
            await Parallel.ForEachAsync(Enumerable.Range(0, required.Length), new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct }, async (i, _) =>
            {
                try { required[i] = forceRequirements ? await dependencies.RecheckAsync(required[i], project, checkBudget.Token).ConfigureAwait(false)
                    : await dependencies.CheckAsync(required[i], project, checkBudget.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { required[i] = required[i] with { State = SkillRequirementState.Unknown, Detail = "Check timed out. Skill files can still be installed." }; }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack dependency check {0}: {1}", required[i].Id, ex.GetType().Name);
                    required[i] = required[i] with { State = SkillRequirementState.Unknown, Detail = "Could not verify this requirement" }; }
            });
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
        var toolErrors = new Dictionary<string, string>(StringComparer.Ordinal);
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
                Report("tool:" + dependency.Key, "Checking requirements...", dependency.Name);
                var okay = false;
                string? detail = null;
                try
                {
                    var checkedTool = await dependencies.CheckAsync(dependency, plan.Project, ct);
                    okay = checkedTool.State == SkillRequirementState.Passed;
                    if (!okay && SkillPackDependencies.CanInstall(checkedTool, plan.Project))
                    {
                        if (packagesDone.Add(dependency.PackageIdentity))
                        {
                            Report("tool:" + dependency.Key, "Installing", dependency.Name + " · " + SkillPackDependencies.Describe(checkedTool, plan.Project));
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
                if (!okay) toolErrors[dependency.Key] = dependency.Name + ": " + UiText.Get(string.IsNullOrWhiteSpace(detail) ? "Manual verification or installation required" : detail);
                Report("tool:" + dependency.Key, okay ? "Installed" : "Required to run", dependency.Name + " · " + detail);
            }
            // Each skill gets one bounded content cache, shared across all its agent roots.
            foreach (var item in plan.Skills)
            {
                ct.ThrowIfCancellationRequested();
                var key = "skill:" + item.Entry.Id;
                Report(key, "Installing", item.Entry.DisplayName);
                var targets = Array.Empty<SkillTargetResult>();
                var error = item.Installed ? null : item.Error;
                if (item.Installed)
                {
                    // A preview can skip a different scope. Never write into that scope if the
                    // installation disappeared while the confirmation window was open.
                    var records = await installs.ReadAsync(ct);
                    var verified = new List<SkillTargetResult>();
                    var verifiedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var target in item.Targets)
                    {
                        try
                        {
                            var record = records.Single(r => r.InstallationId == target.Existing!.InstallationId);
                            if (!verifiedPaths.Contains(record.Destination))
                            {
                                var fileProgress = new Progress<string>(file => Report(key, "Verifying integrity", target.Target.AgentName + " · " + file));
                                await Task.Run(() => installs.VerifyAsync(record, ct, progress: fileProgress), ct);
                                verifiedPaths.Add(record.Destination);
                            }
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
            Status = results.All(r => r.Success) ? toolErrors.Count == 0 ? "Pack installed" : "Skill files installed; runtime requirements remain" : "Pack partially installed";
        }
        catch (OperationCanceledException) { cancelled = true; Status = "Cancelled"; }
        finally
        {
            foreach (var item in plan.Skills) { Requirements.Remove(item.Entry.Id + "|" + plan.Project); requirementCache.Remove(item.Entry.Id + "|" + plan.Project); }
            try { Installed = await installs.ReadAsync(CancellationToken.None); }
            catch (Exception ex) { Fail(ex); }
            SetDownloadProgress(null); Mutating = false; Progress = null; Notify();
        }
        return new(results.ToArray(), cancelled, toolErrors);
    }
}
