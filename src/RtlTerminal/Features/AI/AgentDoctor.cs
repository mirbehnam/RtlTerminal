using System.IO;
using System.Text.RegularExpressions;

namespace RtlTerminal.AI;

internal static class AgentDoctor
{
    internal static string ResultText(CommandResult result) => result.Cancelled ? UiText.Get("Diagnostics cancelled. Review the terminal output.") :
        result.ExitCode is { } code ? string.Format(UiText.Get("Diagnostics finished with exit code {0}. Review the terminal output for findings."), code) :
        UiText.Get("Diagnostics could not complete. Review the terminal output.");
    internal static bool Supports(AgentDefinition definition, AgentInstallation? installation) =>
        definition.Id is "codex" or "claude" && installation is { Runnable: true, DoctorSupported: true };

    internal static bool Advertised(string help) => Regex.IsMatch(help,
        @"(?m)^\s*doctor(?:\s|$)", RegexOptions.CultureInvariant);

    internal static async Task<bool> ProbeAsync(AgentDefinition definition, string executable, string[] arguments, CancellationToken ct)
    {
        if (definition.Id is not ("codex" or "claude")) return false;
        try
        {
            // Root help only: never run a diagnostic or an unknown subcommand during detection.
            var result = await AgentProcesses.RunAsync(executable, arguments, ct).ConfigureAwait(false);
            return result.Code == 0 && Advertised(result.Text);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning("AI doctor capability {0}: {1}", definition.Id, ex.GetType().Name); return false; }
    }

    internal static CommandPlan Plan(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? selected)
    {
        if (!Supports(definition, selected)) throw new NotSupportedException("Doctor is not supported by the selected agent version.");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (snapshot.Environment == "Windows" && !File.Exists(selected!.Path)) throw new IOException("The selected executable no longer exists.");
        var plan = snapshot.Environment == "Windows"
            ? new CommandPlan(Guid.NewGuid(), selected!.Path, ["doctor"], home, "Windows", "Doctor: " + definition.Name, selected.Method)
            : new CommandPlan(Guid.NewGuid(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe"),
                ["--distribution", snapshot.Environment, "--cd", "~", "--exec", selected!.Path, "doctor"], home, snapshot.Environment, "Doctor: " + definition.Name, "WSL; working directory: ~");
        return plan with
        {
            ExitTitle = code => "Doctor: " + definition.Name + " (exit " + code + ")",
            ShowVerifiedIndicator = false
        };
    }
}
