using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal sealed record PackTarget(SkillTarget Target, SkillInstallRecord? Existing, string? Error, bool PreserveExisting = false);
internal sealed record PackSkill(SkillEntry Entry, PackTarget[] Targets, string? Error, string[] Requirements)
{
    internal bool Installed => Targets.Length > 0 && Targets.All(t => t.Existing is not null && t.Error is null);
}
internal sealed record PackDependency(string Key, string Id, string Name, string Constraint, string[] NeededBy,
    ReviewedCli? Release, string Browser, SkillRequirementState State = SkillRequirementState.Unknown, string? Detail = null,
    bool ForceCheck = false, bool Repairable = false)
{
    internal ToolDefinition? Tool => ToolRegistry.ForDependency(Id);
    internal string PackageIdentity => Tool?.Package.Id ?? Key;
    internal ScopedPackageRequest Request(string? project) => new(Id, Constraint, project, Browser);
}
internal sealed record SkillPackPlan(string CatalogId, string CatalogVersion, string PackId, string Name,
    string? Project, PackSkill[] Skills, PackDependency[] Dependencies)
{
    internal bool FilesOnly { get; init; }
}
internal sealed record PackInstallProgress(string Key, string Stage, int Completed, int Total, string? Detail = null,
    RtlTerminal.Downloads.DownloadProgress? Download = null);
internal sealed record PackSkillResult(string SkillId, bool Success, bool AlreadyInstalled, string Message, SkillTargetResult[] Targets);
internal sealed record PackInstallResult(PackSkillResult[] Skills, bool Cancelled, IReadOnlyDictionary<string, string>? ToolErrors = null);
