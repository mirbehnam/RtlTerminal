namespace RtlTerminal.AI;

internal sealed record SuggestedTool(string Id, string Name, string Command, string Package, string Description, string Website);

internal sealed class SuggestedToolsCheck : IDiagnosticCheck
{
    internal static readonly SuggestedTool[] Tools =
    [
        new("ffmpeg", "FFmpeg", "ffmpeg", "Gyan.FFmpeg", "Convert audio and video, extract frames and prepare media for AI workflows.", "https://ffmpeg.org/download.html"),
        new("imagemagick", "ImageMagick", "magick", "ImageMagick.Q16-HDRI", "Resize, crop, convert and prepare images from agent commands.", "https://imagemagick.org/script/download.php")
    ];
    public string Id => "suggested-tools";
    public DiagnosticCategory Category => DiagnosticCategory.SuggestedTools;
    public string Title => "Suggested tools";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => environment == "Windows";
    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var results = new List<DiagnosticResult>();
        var winget = await context.ToolProbe.ProbeAsync("winget", "Windows", false, null, ct).ConfigureAwait(false);
        foreach (var tool in Tools)
        {
            ct.ThrowIfCancellationRequested();
            var installed = await context.ToolProbe.ProbeAsync(tool.Command, "Windows", context.Mode == DiagnosticScanMode.Deep, null, ct).ConfigureAwait(false);
            var status = installed.AccessDenied || installed.TimedOut || installed.Found && !installed.Runnable ? DiagnosticStatus.Unknown :
                installed.Found && installed.Runnable ? DiagnosticStatus.Passed : DiagnosticStatus.Optional;
            var actions = new List<DiagnosticRemediation>();
            if (!installed.Found && !installed.AccessDenied && !installed.TimedOut && winget.Runnable && winget.Path is { } exe)
                actions.Add(new("install-suggested-" + tool.Id, DiagnosticRemediationKind.Command, "Download and install",
                    tool.Description, "Windows", "Installs an optional media tool through Windows Package Manager. Existing projects are not changed.", DocsUrl: tool.Website,
                    InvalidateCheckIds: [Id, "path-environment"],
                    BuildPlan: (directory, _, _) => Task.FromResult(Plan(tool, exe, directory))));
            actions.Add(new("docs-suggested-" + tool.Id, DiagnosticRemediationKind.Documentation, "Official documentation",
                tool.Description, "Windows", "Opens official installation instructions.", DocsUrl: tool.Website));
            results.Add(new("suggested." + tool.Id, Id, Category, "Windows", status, tool.Name,
                status is DiagnosticStatus.Passed or DiagnosticStatus.Optional ? tool.Description : "Installation could not be verified. Recheck before installing.",
                Details: status == DiagnosticStatus.Optional && !winget.Runnable ? "Quick installation requires Windows App Installer (WinGet). Use the official download page if WinGet is unavailable." : null,
                Importance: DependencyImportance.Optional, CheckedAt: DateTimeOffset.UtcNow, TargetPath: installed.Path, Version: installed.Version,
                Remediations: actions.ToArray()));
        }
        return results;
    }
    internal static CommandPlan Plan(SuggestedTool tool, string winget, string directory)
    {
        // Only a locally registered definition can generate a package command.
        if (!Tools.Contains(tool)) throw new ArgumentException("Unknown suggested tool.");
        return new(Guid.NewGuid(), winget, ["install", "--id", tool.Package, "--exact", "--source", "winget"], directory,
            "Windows", "Installing: " + tool.Name, "WinGet")
        {
            Verify = async ct =>
            {
                var result = await new DoctorToolProbe().ProbeAsync(tool.Command, "Windows", true, null, ct).ConfigureAwait(false);
                return result.Found && result.Runnable && result.Version is not null;
            }
        };
    }
}
