using RtlTerminal.Tools;

namespace RtlTerminal.AI;

/// <summary>Overview uses existing observations only; optional inventory never expands Quick Scan's process budget.</summary>
internal sealed class SuggestedToolsCheck(ToolDetectionService? detection = null) : IDiagnosticCheck
{
    internal static IReadOnlyList<ToolDefinition> Tools => ToolRegistry.Suggested.ToArray();
    public string Id => "suggested-tools";
    public DiagnosticCategory Category => DiagnosticCategory.SuggestedTools;
    public string Title => "Suggested tools";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;
    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var cached = await (detection ?? ToolDetectionService.Shared).CachedAsync(context.Environment, ct).ConfigureAwait(false);
        return Tools.Select(tool =>
        {
            var observation = cached.GetValueOrDefault(tool.Id);
            var status = observation?.State switch
            {
                ToolState.Installed or ToolState.VersionUnknown => DiagnosticStatus.Passed,
                ToolState.NotInstalled => DiagnosticStatus.Optional,
                ToolState.Unknown or ToolState.AccessDenied or ToolState.NotRunnable => DiagnosticStatus.Unknown,
                _ => DiagnosticStatus.NotChecked
            };
            return new DiagnosticResult("suggested." + tool.Id, Id, Category, context.Environment, status, tool.Name, tool.Description,
                Details: tool.Notes, Importance: DependencyImportance.Optional, CheckedAt: observation?.CheckedAt ?? default,
                FromCache: observation is not null, IsStale: observation?.Stale ?? false, TargetPath: observation?.Result.Path,
                Version: observation?.Result.Version, Remediations:
                [new("docs-suggested-" + tool.Id, DiagnosticRemediationKind.Documentation, "Official documentation", tool.Description,
                    context.Environment, "Opens official installation instructions.", DocsUrl: tool.Website)]);
        }).ToArray();
    }
}
