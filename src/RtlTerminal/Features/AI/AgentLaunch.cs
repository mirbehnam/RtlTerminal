using System.IO;
using System.Text;

namespace RtlTerminal.AI;

internal record AgentLaunchTarget(AgentDefinition Definition, string Environment, AgentInstallation Installation, DateTimeOffset Checked);

internal static class AgentLaunch
{
    internal static AgentLaunchTarget[] Targets(IEnumerable<AgentSnapshot> snapshots) => snapshots
        .Where(s => s.State is AgentState.Installed or AgentState.UpdateAvailable)
        .SelectMany(s => s.Installations.Where(i => i.Runnable).Select(i => new AgentLaunchTarget(
            AgentCatalog.All.Single(d => d.Id == s.Id), s.Environment, i, s.Checked))).ToArray();

    internal static async Task<AgentLaunchTarget> ValidateAsync(AgentManager manager, AgentLaunchTarget target, CancellationToken ct)
    {
        var fresh = await manager.DetectAsync(target.Definition.Id, target.Environment, target.Environment == "Windows" ? target.Installation.Path : null, ct).ConfigureAwait(false);
        var match = fresh.Installations.FirstOrDefault(i => i.Runnable && string.Equals(i.Path, target.Installation.Path,
            target.Environment == "Windows" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        if (match is null) throw new IOException("The selected agent installation is no longer available. Open Agents to refresh its installation.");
        return target with { Installation = match, Checked = fresh.Checked };
    }

    internal static string PowerShellInput(AgentLaunchTarget target) => "& " + CommandPlan.Quote(target.Installation.Path);
    internal static string CommandPromptInput(AgentLaunchTarget target) => ShellPath.Windows(target.Installation.Path, powerShell: false);
    internal static bool CanReuseCommandPrompt(bool realTerminal, bool sameSession, bool busy, string targetEnvironment) =>
        realTerminal && sameSession && !busy && targetEnvironment == "Windows";

    internal static string WindowsCommand(AgentLaunchTarget target, string? effectivePath = null)
    {
        var script = "$env:PATH=" + CommandPlan.Quote(effectivePath ?? TerminalCommandEnvironment.EffectivePath) + "; " + PowerShellInput(target);
        return ShellPath.WindowsArgument(AgentProcesses.PowerShell) + " -NoLogo -NoProfile -NoExit -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
    }

    internal static string WslCommand(AgentLaunchTarget target, string? directory)
    {
        // Paths and arguments pass through wsl's structured option boundaries; no Linux shell source.
        return WslProfiles.CommandLine(target.Environment, directory) + " --exec " + ShellPath.WindowsArgument(target.Installation.Path);
    }

    internal static bool CanReuse(bool realTerminal, bool sameSession, bool shellBridgeReady, bool environmentCurrent,
        bool busy, string currentEnvironment, string targetEnvironment) => realTerminal && sameSession && shellBridgeReady &&
        environmentCurrent && !busy && string.Equals(currentEnvironment, targetEnvironment, StringComparison.Ordinal);
}
