using System.IO;
using RtlTerminal.Tools;

namespace RtlTerminal.AI;

internal static class DoctorToolPathRepair
{
    internal static bool Needed(ToolObservation? observation, string effectivePath)
    {
        if (observation is not { Verified: true, Stale: false, Result.Environment: "Windows", Result.Path: { } path }) return false;
        var directory = Path.GetDirectoryName(path);
        return directory is not null && !DoctorToolProbe.SplitPath(effectivePath).Any(p =>
            string.Equals(p.TrimEnd('\\', '/'), directory.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
    }
    internal static DiagnosticResult Create(ToolDefinition tool, ToolObservation observation, ToolDetectionService detection)
    {
        var path = observation.Result.Path ?? throw new InvalidOperationException(UiText.Get("Recheck the tool first."));
        var remediation = new DiagnosticRemediation("add-tool-path-" + tool.Id, DiagnosticRemediationKind.InternalRepair,
            "Add to PATH", UiText.Get("Add the verified tool directory to User PATH and this process."), "Windows",
            UiText.Get("Existing terminal sessions keep their current environment. Open a new terminal after this repair."),
            RequiresElevation: true, InvalidateCheckIds: ["suggested-tools"], RefreshAgents: false,
            Apply: async token =>
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(8));
                ToolObservation fresh;
                try { fresh = await detection.ObserveAsync(tool.Id, "Windows", true, deadline.Token, force: true).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { throw new IOException(UiText.Get("Tool verification timed out. PATH was not changed. Recheck and try again.")); }
                if (!fresh.Verified || !string.Equals(fresh.Result.Path, path, StringComparison.OrdinalIgnoreCase) ||
                    fresh.FileLength != observation.FileLength || fresh.FileWriteTicks != observation.FileWriteTicks)
                    throw new IOException(UiText.Get("The executable changed. Recheck before repairing PATH."));
                token.ThrowIfCancellationRequested();
                var result = await Task.Run(() => DoctorPathRepair.AddAgentDirectories([(path, Path.GetDirectoryName(path)!)]), token).ConfigureAwait(false);
                await detection.InvalidateAsync([tool.Id], CancellationToken.None).ConfigureAwait(false);
                return result;
            });
        return new("tool-path-" + tool.Id, "suggested-tools", DiagnosticCategory.SuggestedTools, "Windows",
            DiagnosticStatus.Warning, tool.Name, UiText.Get("Installed outside PATH"), Details: path,
            TargetPath: path, Version: observation.Result.Version, Remediations: [remediation]);
    }
}
