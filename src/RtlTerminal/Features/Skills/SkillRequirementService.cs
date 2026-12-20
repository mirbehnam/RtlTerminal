using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RtlTerminal.AI;
using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal enum SkillRequirementState { Passed, Missing, Outdated, Unknown }
internal sealed record SkillRequirementResult(string Id, string Name, bool Optional, SkillRequirementState State, string Detail, bool Repairable = false);

// Fixed reviewed ID mappings only. Catalog text is never used as a command.
internal sealed class SkillRequirementService
{
    private readonly Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>> probe;
    private readonly Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>> recheck;
    private readonly ScopedPackageInstaller packages;
    private readonly TimeSpan checkDeadline;
    internal SkillRequirementService(DoctorToolProbe? probe = null, Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>>? testProbe = null,
        Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>>? testRecheck = null, TimeSpan? checkDeadline = null)
    {
        var toolProbe = probe ?? new();
        this.probe = testProbe ?? ((tool, run, minimum, ct) => toolProbe.ProbeAsync(tool, "Windows", run, minimum, ct));
        recheck = testRecheck ?? testProbe ?? ((tool, run, minimum, ct) => toolProbe.ProbeAsync(tool, "Windows", run, minimum, ct, force: true));
        packages = new(this.probe);
        this.checkDeadline = checkDeadline ?? TimeSpan.FromSeconds(10);
        if (this.checkDeadline <= TimeSpan.Zero || this.checkDeadline > TimeSpan.FromSeconds(10)) throw new ArgumentOutOfRangeException(nameof(checkDeadline));
    }
    internal async Task<string> ContextFingerprintAsync(SkillEntry entry, string? project, CancellationToken ct)
    {
        var metadata = SkillLocalProfile.Requirements(entry);
        var identity = new System.Text.StringBuilder(metadata.GetRawText()).Append('|').Append(entry.Revision).Append('|').Append(entry.ContentId).Append('|').Append(project)
            .Append('|').Append(TerminalCommandEnvironment.PathIdentity(TerminalCommandEnvironment.EffectivePath));
        void Stamp(string path)
        {
            try
            {
                var file = new FileInfo(path);
                identity.Append('|').Append(path).Append(':').Append(file.Exists ? file.Length : -1).Append(':').Append(file.Exists ? file.LastWriteTimeUtc.Ticks : 0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { identity.Append('|').Append(ex.GetType().Name); }
        }
        foreach (var dep in metadata.Array("required").Concat(metadata.Array("optional")))
        {
            var id = dep.Text("id");
            identity.Append('|').Append(ToolDetectionService.Revision(id));
            var definition = Tools.ToolRegistry.ForDependency(id);
            if (definition is not null || id.StartsWith("python-package/", StringComparison.Ordinal))
            {
                identity.Append('|').Append(Tools.ToolDetectionService.Revision(definition?.Id ?? "python"));
                var candidate = await probe(definition?.Executables[0] ?? "python", false, null, ct).ConfigureAwait(false);
                if (candidate.Path is { } path) Stamp(path);
            }
            if (ToolRegistry.Manual(id) is { Kind: DependencyKind.NodePackage or DependencyKind.Library, Package: { } package })
            {
                var roots = new List<string>();
                if (project is null && await packages.NodeRootAsync(null, ct).ConfigureAwait(false) is { } global) roots.Add(global);
                for (var current = project; current is not null && roots.Count < 32; current = Path.GetDirectoryName(current)) roots.Add(Path.Combine(current, "node_modules"));
                foreach (var root in roots) Stamp(Path.Combine(root, package, "package.json"));
            }
        }
        if (project is not null)
        {
            Stamp(Path.Combine(project, ".venv", "pyvenv.cfg"));
            var site = Path.Combine(project, ".venv", "Lib", "site-packages");
            identity.Append('|').Append(Directory.Exists(site) ? Directory.GetLastWriteTimeUtc(site).Ticks : 0);
        }
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity.ToString())));
    }
    internal async Task<SkillRequirementResult[]> CheckAsync(SkillEntry entry, string? project, CancellationToken ct, bool force = false)
    {
        var probe = force ? recheck : this.probe;
        var deps = SkillLocalProfile.Requirements(entry);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(checkDeadline);
        using var slots = new SemaphoreSlim(3);
        return await Task.WhenAll(new[] { "required", "optional" }.SelectMany(kind => deps.Array(kind).Select(dep => CheckOneAsync(kind, dep)))).ConfigureAwait(false);
        async Task<SkillRequirementResult> CheckOneAsync(string kind, JsonElement dep)
        {
            ct.ThrowIfCancellationRequested();
            var id = dep.Text("id"); var name = dep.Text("name"); var constraint = dep.Text("versionConstraint");
            SkillRequirementState state; string detail; var repairable = false;
            try
            {
                await slots.WaitAsync(budget.Token).ConfigureAwait(false);
                try
                {

                if (entry.LocalProfile is not null && id.StartsWith("cli/", StringComparison.Ordinal))
                {
                    var cli = ToolRegistry.ForDependency(id);
                    var release = ReviewedCli.Match(cli?.Id ?? "", entry.Revision, entry.LocalProfile.Tools[id]);
                    var found = cli is null ? null : await probe(cli.Executables[0], false, null, budget.Token).ConfigureAwait(false);
                    var version = release is null ? null : await release.InstalledVersionAsync(found?.Path, budget.Token).ConfigureAwait(false);
                    state = release is null || found is null || found.AccessDenied || found.TimedOut || found.Error is not null
                        ? SkillRequirementState.Unknown : !found.Found ? SkillRequirementState.Missing :
                        version is null ? SkillRequirementState.Unknown : CheckVersion(version, constraint);
                    detail = version ?? UiText.Get("Manual verification or installation required");
                }
                else if (Tools.ToolRegistry.ForDependency(id) is { } definition)
                {
                    var tool = definition.Executables[0];
                    var minimum = Minimum(constraint);
                    var found = await probe(tool, true, minimum, budget.Token).ConfigureAwait(false);
                    repairable = found.Found && !found.Runnable && !found.AccessDenied && !found.TimedOut &&
                        (found.Error == DoctorToolProbe.MissingDllError || found.Error?.StartsWith("Exited with code ", StringComparison.Ordinal) == true);
                    state = found.AccessDenied || found.TimedOut || found.Error is not null && !found.Found || found.Found && !found.Runnable ? SkillRequirementState.Unknown : !found.Found ? SkillRequirementState.Missing :
                        found.MeetsMinimumVersion == false ? SkillRequirementState.Outdated : constraint != "" && (minimum is null || found.MeetsMinimumVersion is null) ? SkillRequirementState.Unknown : SkillRequirementState.Passed;
                    detail = found.Error ?? found.Version ?? (found.Found ? "Found locally" : "Not installed");
                    if (constraint.StartsWith('=') && found.Runnable && !found.AccessDenied && !found.TimedOut && found.Version is { } exact)
                        state = CheckVersion(exact, constraint);
                }
                else if (ToolRegistry.Manual(id) is not null)
                {
                    var request = new ScopedPackageRequest(id, constraint, project, SkillBrowserRequest.Consumer(entry));
                    var observed = await packages.CheckAsync(request, budget.Token).ConfigureAwait(false);
                    state = observed.Installed ? SkillRequirementState.Passed : observed.Missing ? SkillRequirementState.Missing :
                        observed.Version is not null ? SkillRequirementState.Outdated : SkillRequirementState.Unknown;
                    detail = observed.Detail;
                }
                else { state = SkillRequirementState.Unknown; detail = "Requires manual verification"; }
                }
                finally { slots.Release(); }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { state = SkillRequirementState.Unknown; detail = "Check timed out. Skill files can still be installed."; }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skill requirement {0}: {1}", id, ex.GetType().Name); state = SkillRequirementState.Unknown; detail = "Could not verify this requirement"; }
            return new(id, name, kind == "optional", state, detail, repairable);
        }
    }
    internal static string? Minimum(string constraint) => Regex.Match(constraint, @"^>=\s*(\d+(?:\.\d+){1,3})$", RegexOptions.CultureInvariant).Groups[1] is { Success: true } match ? match.Value : null;
    internal static SkillRequirementState CheckVersion(string value, string constraint)
    {
        if (constraint == "") return SkillRequirementState.Passed;
        if (constraint.StartsWith('='))
            return value == constraint[1..] ? SkillRequirementState.Passed : SkillRequirementState.Unknown;
        var minimum = Minimum(constraint);
        return minimum is not null && Version.TryParse(minimum, out var required) && Version.TryParse(value, out var version)
            ? version >= required ? SkillRequirementState.Passed : SkillRequirementState.Outdated : SkillRequirementState.Unknown;
    }
}
