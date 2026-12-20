using System.IO;
using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

// Only required local-profile dependencies participate. Optional metadata is never
// permission to install unrelated upstream services.
internal class SkillPackDependencies
{
    private readonly ToolInstallationService tools;
    private readonly ScopedPackageInstaller packages;
    private readonly SkillRequirementService requirements;
    internal SkillPackDependencies(ToolInstallationService? tools = null, ScopedPackageInstaller? packages = null,
        SkillRequirementService? requirements = null)
    { this.tools = tools ?? new(); this.packages = packages ?? new(); this.requirements = requirements ?? new(); }

    internal static PackDependency[] Collect(IEnumerable<PackSkill> skills, string? project = null)
    {
        var requests = new List<PackDependency>();
        foreach (var item in skills.Where(s => s.Error is null && s.Targets.Any(t => t.Error is null)))
        {
            foreach (var dep in SkillLocalProfile.Requirements(item.Entry).Array("required"))
                Add(dep.Text("id"), dep.Text("versionConstraint"), dep.Text("name"), item.Entry);
        }
        void Add(string id, string constraint, string name, SkillEntry skill)
        {
            var browser = id == "system-tool/chromium" ? SkillBrowserRequest.Consumer(skill) : "";
            var release = ReviewedCli.Match(ToolRegistry.ForDependency(id)?.Id ?? "", skill.Revision,
                skill.LocalProfile?.Tools.GetValueOrDefault(id) ?? "");
            var key = id + (browser == "" ? "" : "|" + browser);
            requests.Add(new(key, id, ToolRegistry.ForDependency(id)?.Name ?? ToolRegistry.Manual(id)?.Name ?? name, constraint, [skill.Id], release, browser));
            if (id.StartsWith("python-package/", StringComparison.Ordinal))
                requests.Add(new("runtime/python", "runtime/python", "Python", "", [skill.Id], null, ""));
            if (id.StartsWith("node-package/", StringComparison.Ordinal) || id.StartsWith("library/", StringComparison.Ordinal) || release is not null || id == "runtime/pnpm")
                requests.Add(new("runtime/node", "runtime/node", "Node.js", release is null ? "" : ">=" + release.MinimumNode, [skill.Id], null, ""));
            if (project is not null && System.IO.File.Exists(System.IO.Path.Combine(project, "pnpm-lock.yaml")) &&
                (id.StartsWith("node-package/", StringComparison.Ordinal) || id.StartsWith("library/", StringComparison.Ordinal)))
                requests.Add(new("runtime/pnpm", "runtime/pnpm", "pnpm", "", [skill.Id], null, ""));
        }
        return requests.GroupBy(r => r.Key, StringComparer.Ordinal).Select(group =>
        {
            var first = group.First();
            var constraints = group.Select(r => r.Constraint).Where(c => c != "").Distinct().ToArray();
            var exact = constraints.Where(c => c.StartsWith('=')).Select(c => c[1..]).Distinct().ToArray();
            var valid = constraints.All(ScopedPackageInstaller.SafeConstraint);
            var min = constraints.Where(c => c.StartsWith(">=", StringComparison.Ordinal)).Select(c => Version.Parse(c[2..])).DefaultIfEmpty().Max();
            var constraint = exact.Length == 1 ? "=" + exact[0] : min is not null ? ">=" + min : "";
            var conflict = !valid || exact.Length > 1 || exact.Length == 1 && min is not null && Version.Parse(exact[0]) < min ||
                group.Select(r => r.Release).Distinct().Count() > 1;
            return first with { Constraint = constraint, NeededBy = group.SelectMany(r => r.NeededBy).Distinct().ToArray(),
                Detail = conflict ? "Conflicting dependency versions" : null };
        }).OrderBy(d => Order(d.Id)).ThenBy(d => d.Key, StringComparer.Ordinal).ToArray();
    }
    private static int Order(string id) => id is "runtime/node" or "runtime/python" ? 0 :
        id == "runtime/pnpm" ? 1 : id.StartsWith("cli/", StringComparison.Ordinal) ? 2 : id == "system-tool/chromium" ? 4 : 3;

    internal virtual Task<PackDependency> RecheckAsync(PackDependency dependency, string? project, CancellationToken ct) =>
        CheckAsync(dependency with { ForceCheck = true }, project, ct);

    internal virtual async Task<PackDependency> CheckAsync(PackDependency dependency, string? project, CancellationToken ct)
    {
        if (dependency.Detail == "Conflicting dependency versions") return dependency;
        if (dependency.Tool is { } tool)
        {
            var data = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                dependencies = new { required = new[] { new { id = dependency.Id, name = dependency.Name, versionConstraint = dependency.Constraint } },
                    optional = Array.Empty<string>() }
            });
            if (dependency.Release is { } release)
            {
                var probe = await ToolDetectionService.Shared.ObserveAsync(tool.Id, "Windows", false, ct).ConfigureAwait(false);
                var version = await release.InstalledVersionAsync(probe.Result.Path, ct).ConfigureAwait(false);
                return dependency with { State = version == release.Version ? SkillRequirementState.Passed :
                    !probe.Result.Found && !probe.Result.AccessDenied && !probe.Result.TimedOut && probe.Result.Error is null ? SkillRequirementState.Missing : SkillRequirementState.Unknown,
                    Detail = version ?? (probe.Result.Found ? "Installed version requires review" : "Not installed") };
            }
            var result = (await requirements.CheckAsync(new(data), project, ct, dependency.ForceCheck).ConfigureAwait(false)).Single();
            return dependency with { State = result.State, Detail = result.Detail, Repairable = result.Repairable };
        }
        var observed = await packages.CheckAsync(dependency.Request(project), ct).ConfigureAwait(false);
        return dependency with { State = observed.Installed ? SkillRequirementState.Passed : observed.Missing ?
            SkillRequirementState.Missing : observed.Version is not null ? SkillRequirementState.Outdated : SkillRequirementState.Unknown, Detail = observed.Detail };
    }

    internal static bool CanInstall(PackDependency dependency, string? project) =>
        (dependency.Tool is { } reviewed ? ToolInstallationPolicy.IsHelper(reviewed) : ToolInstallationPolicy.IsHelperPackage(dependency.Id)) &&
        (NeedsFfmpegRepair(dependency) || dependency.State == SkillRequirementState.Missing || dependency.State == SkillRequirementState.Outdated &&
            dependency.Id == "runtime/node" && SkillRequirementService.Minimum(dependency.Constraint) is not null) &&
        dependency.Detail != "Conflicting dependency versions" && (dependency.Release is not null ||
        dependency.Tool?.CanInstallOnWindows == true && !dependency.Constraint.StartsWith('=') ||
        ScopedPackageInstaller.Supports(dependency.Request(project)));

    private static bool NeedsFfmpegRepair(PackDependency dependency) =>
        dependency.Tool is { CanInstallOnWindows: true, Package.Id: "ffmpeg-distribution" } &&
        (dependency.Repairable || dependency.Detail == RtlTerminal.AI.DoctorToolProbe.MissingDllError);

    internal static string Describe(PackDependency dependency, string? project)
    {
        if (dependency.Tool is { } manualTool && !ToolInstallationPolicy.IsHelper(manualTool))
            return UiText.Get("Install manually") + " · " + manualTool.Website;
        if (dependency.Tool is null && !ToolInstallationPolicy.IsHelperPackage(dependency.Id))
            return UiText.Get("Install manually") + " · " + ToolRegistry.Manual(dependency.Id)?.Documentation;
        if (dependency.Release is { } cli) return "npm " + string.Join(" ", cli.Arguments);
        if (dependency.Tool is { } tool)
            return tool.Package.Method switch
            {
                ToolInstallMethod.WinGet => "winget install --id " + tool.Package.PackageId + " --exact --source winget",
                ToolInstallMethod.Npm => "npm install --global " + tool.Package.PackageId,
                _ => tool.Website
            };
        var definition = ToolRegistry.Manual(dependency.Id);
        if (definition?.Kind == DependencyKind.Browser)
            return dependency.Browser == "hyperframes"
                ? UiText.Get("Use installed Chrome for HyperFrames or download the pinned Chromium build")
                : "Chromium · " + dependency.Browser + " · " + definition.Documentation;
        if (!ScopedPackageInstaller.Supports(dependency.Request(project))) return definition?.Documentation ?? "Manual verification or installation required";
        return definition?.Kind == DependencyKind.PythonDistribution
            ? "python -m pip install " + (project is null ? "--user " : "(.venv) ") + definition.Package + dependency.Constraint
            : (project is not null && System.IO.File.Exists(System.IO.Path.Combine(project, "pnpm-lock.yaml")) ? "pnpm add " : "npm install ") +
                (project is null ? "--global " : "--save-dev ") + definition?.Package + dependency.Constraint;
    }

    internal virtual async Task<bool> InstallAsync(PackDependency dependency, string? project, TerminalCommandHost host,
        IProgress<ToolOperationProgress>? progress, CancellationToken ct)
    {
        if (dependency.Tool is { } reviewed) ToolInstallationPolicy.RequireHelper(reviewed);
        else if (!ToolInstallationPolicy.IsHelperPackage(dependency.Id)) throw new NotSupportedException("Install manually");
        var current = await CheckAsync(dependency, project, ct).ConfigureAwait(false);
        if (current.State == SkillRequirementState.Passed) return true;
        if (!CanInstall(current, project)) return false;
        if (current.Tool is { } tool)
        {
            var plan = await tools.PlanAsync(tool, "Windows", project ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ct, release: current.Release, unattended: true,
                minimumVersion: current.Id == "runtime/node" ? SkillRequirementService.Minimum(current.Constraint) : null).ConfigureAwait(false);
            var result = await tools.InstallAsync(plan, host, progress, ct).ConfigureAwait(false);
            if (result.Cancelled) throw new OperationCanceledException(ct);
            if (!result.Verified) throw new IOException(result.Message);
        }
        else
        {
            if (current.State == SkillRequirementState.Outdated) return false;
            var result = await packages.InstallAsync(current.Request(project), host, ct,
                progress is null ? null : new Progress<RtlTerminal.Downloads.DownloadProgress>(p => progress.Report(new(p.Stage, p)))).ConfigureAwait(false);
            if (!result.Verified) throw new IOException(result.Detail);
        }
        return (await CheckAsync(dependency, project, ct).ConfigureAwait(false)).State == SkillRequirementState.Passed;
    }
}
