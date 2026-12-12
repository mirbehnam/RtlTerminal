using RtlTerminal.Tools;

namespace RtlTerminal.AI;

internal sealed class MediaToolsHealthCheck(ToolDetectionService? detection = null) : IDiagnosticCheck
{
    public string Id => "media-tools-health";
    public DiagnosticCategory Category => DiagnosticCategory.DevelopmentTools;
    public string Title => "FFmpeg and FFprobe";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => environment == "Windows";

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        if (!SupportsEnvironment(context.Environment)) return [];
        var scanner = detection ?? ToolDetectionService.Shared;
        var checks = await Task.WhenAll(new[] { "ffmpeg", "ffprobe" }.Select(id =>
            scanner.ObserveAsync(id, context.Environment, true, ct, force: true))).ConfigureAwait(false);
        var hasMedia = checks.Any(check => check.Result.Found);
        return checks.Where(check => check.Result.Found || hasMedia || check.State is ToolState.Unknown or ToolState.AccessDenied).Select(check =>
        {
            var result = check.Result;
            var status = result.BrokenFirstPath is not null ? DiagnosticStatus.Warning : check.State switch
            {
                ToolState.Installed or ToolState.VersionUnknown => DiagnosticStatus.Passed,
                ToolState.NotRunnable or ToolState.NotInstalled => DiagnosticStatus.Failed,
                _ => DiagnosticStatus.Unknown
            };
            var summary = result.BrokenFirstPath is not null ? "An earlier PATH copy fails. Doctor found a working copy later in PATH." :
                result.Runnable ? "Executable verified" : check.State == ToolState.NotInstalled ? "Missing package component" : result.Error ?? "Could not verify this requirement";
            return new DiagnosticResult("media-health." + result.ToolId, Id, Category, context.Environment, status, result.DisplayName, summary,
                Details: result.BrokenFirstPath is null ? result.Error : result.BrokenFirstError + "\n" + result.Path,
                CheckedAt: check.CheckedAt, TargetPath: result.BrokenFirstPath ?? result.Path, Version: result.Version);
        }).ToArray();
    }
}
