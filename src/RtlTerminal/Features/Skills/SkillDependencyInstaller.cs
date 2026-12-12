using System.IO;
using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal sealed record SkillDependencyOption(SkillRequirementResult Requirement, ToolDefinition? Tool, string Constraint,
    ReviewedCli? Release = null, ScopedPackageRequest? Browser = null)
{
    internal string PackageIdentity => Tool?.Package.Id ?? Requirement.Id;
    internal bool RepairMedia => Tool is { CanInstallOnWindows: true, Package.Id: "ffmpeg-distribution" } &&
        Requirement.Detail == AI.DoctorToolProbe.MissingDllError;
    internal bool CanInstall => RepairMedia || Requirement.State == SkillRequirementState.Missing &&
        (Browser is not null || Release is not null || !Constraint.StartsWith('=') && Tool?.CanInstallOnWindows == true);
}
internal sealed record SkillDependencyPlan(SkillDependencyOption[] Options, ToolInstallationPlan[] Installations)
{
    internal ScopedPackageRequest[] Browsers { get; init; } = [];
    internal bool Includes(string packageId) =>
        Installations.Any(p => p.Tool.Package.Id == packageId) || Browsers.Any(b => b.Id == packageId);
}

/// <summary>Skills adapter to the existing registry, requirement evaluator and tool installer, not a second installer.</summary>
internal sealed class SkillDependencyInstaller
{
    private readonly SkillRequirementService requirements;
    private readonly ToolInstallationService tools;
    internal SkillDependencyInstaller(SkillRequirementService? requirements = null, ToolInstallationService? tools = null)
    { this.requirements = requirements ?? new(); this.tools = tools ?? new(); }
    internal async Task<SkillDependencyOption[]> CheckAsync(SkillEntry entry, string? project, CancellationToken ct)
    {
        var checkedRequirements = await requirements.CheckAsync(entry, project, ct).ConfigureAwait(false);
        var metadata = SkillLocalProfile.Requirements(entry);
        return checkedRequirements.Select(result => new SkillDependencyOption(result, ToolRegistry.ForDependency(result.Id),
            metadata.Array("required").Concat(metadata.Array("optional")).First(d => d.Text("id") == result.Id).Text("versionConstraint"),
            ReviewedCli.Match(ToolRegistry.ForDependency(result.Id)?.Id ?? "", entry.Revision,
                entry.LocalProfile?.Tools.GetValueOrDefault(result.Id) ?? ""),
            BrowserRequest(entry, project, result.Id, metadata))).ToArray();
    }
    private static ScopedPackageRequest? BrowserRequest(SkillEntry entry, string? project, string id, System.Text.Json.JsonElement metadata)
    {
        if (id != "system-tool/chromium") return null;
        var constraint = metadata.Array("required").Concat(metadata.Array("optional")).First(d => d.Text("id") == id).Text("versionConstraint");
        var request = new ScopedPackageRequest(id, constraint, project, SkillBrowserRequest.Consumer(entry));
        return ScopedPackageInstaller.Supports(request) ? request : null;
    }
    internal async Task<SkillDependencyPlan> PrepareAsync(SkillEntry entry, string? project, IEnumerable<string> selected, CancellationToken ct)
    {
        var options = await CheckAsync(entry, project, ct).ConfigureAwait(false);
        var approved = selected.ToHashSet(StringComparer.Ordinal);
        if (approved.Any(id => !options.Any(o => o.Requirement.Id == id && (o.Tool is not null || o.Browser is not null))))
            throw new InvalidDataException("An unregistered dependency was selected.");
        var plans = new List<ToolInstallationPlan>();
        var browsers = new List<ScopedPackageRequest>();
        foreach (var group in options.Where(o => approved.Contains(o.Requirement.Id) && o.Requirement.State != SkillRequirementState.Passed).GroupBy(o => o.PackageIdentity))
        {
            if (group.Any(o => !o.CanInstall)) throw new NotSupportedException("This requirement needs manual installation.");
            if (group.First().Browser is { } browser) { browsers.Add(browser); continue; }
            // Version upgrades are not silently substituted for this install-only provider.
            plans.Add(await tools.PlanAsync(group.First().Tool!, "Windows", project ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ct, preferPortable: group.Any(o => o.RepairMedia), release: group.First().Release).ConfigureAwait(false));
        }
        return new(options, plans.ToArray()) { Browsers = browsers.ToArray() };
    }
    internal async Task InstallAsync(SkillEntry entry, string? project, SkillDependencyPlan plan, TerminalCommandHost host,
        IProgress<ToolOperationProgress>? progress, CancellationToken ct, bool toolsOnly = false, bool allowManual = false)
    {
        foreach (var installation in plan.Installations)
        {
            ct.ThrowIfCancellationRequested();
            var result = await tools.InstallAsync(installation, host, progress, ct).ConfigureAwait(false);
            if (result.Cancelled) throw new OperationCanceledException(ct);
            if (!result.Verified) throw new IOException("Dependency installation was not verified. Skill files have not been installed.");
        }
        var packages = new ScopedPackageInstaller();
        foreach (var browser in plan.Browsers)
        {
            progress?.Report(new("Preparing"));
            var result = await packages.InstallAsync(browser, host, ct,
                progress is null ? null : new Progress<RtlTerminal.Downloads.DownloadProgress>(p => progress.Report(new(p.Stage, p)))).ConfigureAwait(false);
            if (!result.Verified) throw new IOException(result.Detail);
        }
        if (toolsOnly) return;
        var remaining = await CheckAsync(entry, project, ct).ConfigureAwait(false);
        if (remaining.Any(o => !o.Requirement.Optional && o.Requirement.State != SkillRequirementState.Passed &&
            (!allowManual || plan.Includes(o.PackageIdentity) ||
             !plan.Options.Any(p => p.Requirement.Id == o.Requirement.Id && p.Requirement.State != SkillRequirementState.Passed))))
            throw new InvalidOperationException("Required dependencies are missing or unverified. Review them before installing the skill.");
    }
}
