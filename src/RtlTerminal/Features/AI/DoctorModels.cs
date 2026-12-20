using System.Net.Http;
using System.Text.Json.Serialization;

namespace RtlTerminal.AI;

internal enum DiagnosticStatus
{
    Passed,
    Warning,
    Failed,
    Optional,
    NotApplicable,
    Unknown,
    NotChecked,
    Checking,
    Cancelled
}

internal enum DiagnosticCategory
{
    SystemEnvironment,
    ShellEnvironment,
    Wsl,
    DevelopmentRuntimes,
    DevelopmentTools,
    PackageManagers,
    AiAgents,
    PathEnvironment,
    Dependencies,
    Network,
    Permissions,
    Configuration,
    TerminalIntegration,
    SuggestedTools
}

internal enum DiagnosticScanMode { Quick, Deep }

internal enum DependencyImportance { Required, Recommended, Optional }

internal enum DiagnosticRemediationKind
{
    Command,
    EnvironmentRefresh,
    ManualSteps,
    Documentation,
    InternalRepair
}

/// <summary>
/// Declarative prerequisite contract shared by AI Setup Doctor and future AI Hub features
/// (such as Skill Library and MCP Server Manager) so tool/runtime checks are never duplicated.
/// </summary>
internal sealed record DiagnosticRequirement(
    string Id,
    string ToolId,
    string DisplayName,
    DependencyImportance Importance,
    string Reason,
    string? RequiredBy = null,
    string? MinimumVersion = null,
    string[]? SupportedEnvironments = null);

internal sealed record DiagnosticRemediation(
    string Id,
    DiagnosticRemediationKind Kind,
    string Title,
    string Summary,
    string TargetEnvironment,
    string Impact,
    string? DocsUrl = null,
    bool RequiresElevation = false,
    string[]? ManualSteps = null,
    string[]? InvalidateCheckIds = null,
    [property: JsonIgnore] Func<string, AgentManager, CancellationToken, Task<CommandPlan>>? BuildPlan = null,
    [property: JsonIgnore] Func<CancellationToken, Task<string>>? Apply = null,
    bool RefreshAgents = true)
{
    [JsonIgnore]
    internal bool HasExecutableAction =>
        Kind is DiagnosticRemediationKind.EnvironmentRefresh ||
        (Kind == DiagnosticRemediationKind.InternalRepair && Apply is not null) ||
        (Kind == DiagnosticRemediationKind.Command && BuildPlan is not null);
}

internal sealed record DiagnosticResult(
    string Id,
    string CheckId,
    DiagnosticCategory Category,
    string Environment,
    DiagnosticStatus Status,
    string Title,
    string Summary,
    string? Details = null,
    string? Impact = null,
    string? AffectedComponent = null,
    DependencyImportance? Importance = null,
    DateTimeOffset CheckedAt = default,
    bool FromCache = false,
    bool IsStale = false,
    string? TargetPath = null,
    string? Version = null,
    DiagnosticRemediation[]? Remediations = null)
{
    internal DiagnosticRemediation[] SafeRemediations => Remediations ?? [];
}

internal sealed record DiagnosticSummary(
    int Passed,
    int Warning,
    int Failed,
    int Optional,
    int Unknown,
    int NotChecked,
    int Other,
    DiagnosticStatus OverallStatus);

internal sealed record DiagnosticProgress(
    int CompletedChecks,
    int TotalChecks,
    string CurrentCheckTitle,
    DiagnosticResult[] LatestResults);

internal sealed record DiagnosticReportSnapshot(
    string Environment,
    DiagnosticScanMode Mode,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    bool Cancelled,
    DiagnosticResult[] Results)
{
    internal DiagnosticSummary Summary => DiagnosticMetadata.Summarize(Results, Cancelled);
}

internal interface IDiagnosticCheck
{
    string Id { get; }
    DiagnosticCategory Category { get; }
    string Title { get; }
    bool DeepOnly { get; }
    bool SupportsEnvironment(string environment);
    Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct);
}

internal sealed class DiagnosticContext
{
    internal required string Environment { get; init; }
    internal required DiagnosticScanMode Mode { get; init; }
    internal required string WorkingDirectory { get; init; }
    internal required AgentManager AgentManager { get; init; }
    internal required DoctorToolProbe ToolProbe { get; init; }
    internal required Func<HttpClient> HttpFactory { get; init; }
    internal Func<IReadOnlyList<(string Title, string? EnvironmentPathAtStart)>>? ActivePanesProvider { get; init; }
    internal IReadOnlyDictionary<string, AgentSnapshot> AgentSnapshots { get; set; } = new Dictionary<string, AgentSnapshot>();
}

internal static class DiagnosticMetadata
{
    internal static string CategoryLabel(DiagnosticCategory category) => category switch
    {
        DiagnosticCategory.SuggestedTools => "Suggested tools",
        DiagnosticCategory.SystemEnvironment => "System Environment",
        DiagnosticCategory.ShellEnvironment => "Shell Environment",
        DiagnosticCategory.Wsl => "WSL",
        DiagnosticCategory.DevelopmentRuntimes => "Development Runtimes",
        DiagnosticCategory.DevelopmentTools => "Development Tools",
        DiagnosticCategory.PackageManagers => "Package Managers",
        DiagnosticCategory.AiAgents => "AI Agents",
        DiagnosticCategory.PathEnvironment => "PATH & Environment",
        DiagnosticCategory.Dependencies => "Dependencies",
        DiagnosticCategory.Network => "Network",
        DiagnosticCategory.Permissions => "Permissions",
        DiagnosticCategory.Configuration => "Configuration",
        DiagnosticCategory.TerminalIntegration => "RTL Terminal Integration",
        _ => category.ToString()
    };

    internal static string StatusLabel(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Passed => "Passed",
        DiagnosticStatus.Warning => "Warning",
        DiagnosticStatus.Failed => "Failed",
        DiagnosticStatus.Optional => "Optional",
        DiagnosticStatus.NotApplicable => "Not applicable",
        DiagnosticStatus.Unknown => "Unknown",
        DiagnosticStatus.NotChecked => "Not checked",
        DiagnosticStatus.Checking => "Checking",
        DiagnosticStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    internal static string StatusIcon(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Passed => "✓",
        DiagnosticStatus.Warning => "!",
        DiagnosticStatus.Failed => "✕",
        DiagnosticStatus.Optional => "○",
        DiagnosticStatus.NotApplicable => "–",
        DiagnosticStatus.Unknown => "?",
        DiagnosticStatus.NotChecked => "·",
        DiagnosticStatus.Checking => "◌",
        DiagnosticStatus.Cancelled => "■",
        _ => "·"
    };

    internal static int Priority(DiagnosticResult result) =>
        result.Id == "pkg.npm" && result.Status == DiagnosticStatus.Failed ? 0 :
        result.Status == DiagnosticStatus.Failed ? 1 :
        result.Id == "tools.git" && result.Status == DiagnosticStatus.Warning ? 2 :
        result.Status == DiagnosticStatus.Warning ? 3 :
        result.Status == DiagnosticStatus.Unknown ? 4 :
        result.Status == DiagnosticStatus.Optional ? 5 : 6;

    internal static DiagnosticSummary Summarize(IReadOnlyList<DiagnosticResult> results, bool cancelled)
    {
        int passed = 0, warning = 0, failed = 0, optional = 0, unknown = 0, notChecked = 0, other = 0;
        foreach (var r in results)
        {
            if (r.Category == DiagnosticCategory.SuggestedTools) continue; // Optional inventory is not system health.
            switch (r.Status)
            {
                case DiagnosticStatus.Passed: passed++; break;
                case DiagnosticStatus.Warning: warning++; break;
                case DiagnosticStatus.Failed: failed++; break;
                case DiagnosticStatus.Optional: optional++; break;
                case DiagnosticStatus.Unknown: unknown++; break;
                case DiagnosticStatus.NotChecked: notChecked++; break;
                default: other++; break;
            }
        }
        var overall = cancelled && failed == 0 && warning == 0 && passed == 0
            ? DiagnosticStatus.Cancelled
            : failed > 0
                ? DiagnosticStatus.Failed
                : warning > 0
                    ? DiagnosticStatus.Warning
                    : passed > 0
                        ? DiagnosticStatus.Passed
                        : unknown > 0
                            ? DiagnosticStatus.Unknown
                            : DiagnosticStatus.NotChecked;
        return new(passed, warning, failed, optional, unknown, notChecked, other, overall);
    }
}
