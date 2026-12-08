using System.Text;
using System.Security.Principal;

namespace RtlTerminal.AI;

/// <summary>Wraps only confirmed provider-owned Windows repair plans for optional UAC elevation.</summary>
internal static class DoctorRepairCommands
{
    internal static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
    internal static CommandPlan ForExecution(CommandPlan plan, bool requiresElevation, bool elevated)
    {
        if (!requiresElevation || elevated) return plan;
        if (plan.Environment != "Windows") throw new NotSupportedException("Windows UAC cannot elevate a Linux repair. Use the distribution's documented permission steps.");
        var payload = "$ErrorActionPreference='Stop'; Set-Location -LiteralPath " + CommandPlan.Quote(plan.WorkingDirectory) + "; " + plan.Command + "; if ($null -ne $LASTEXITCODE) { exit $LASTEXITCODE }; exit 0";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(payload));
        var wrapper = "$ErrorActionPreference='Stop'; try { $p=Start-Process -FilePath " + CommandPlan.Quote(TerminalCommandEnvironment.PowerShell) +
            " -Verb RunAs -ArgumentList @('-NoProfile','-EncodedCommand','" + encoded + "') -Wait -PassThru; exit $p.ExitCode } catch { [Console]::Error.WriteLine('Administrator permission was declined or the repair could not start.'); exit 1223 }";
        return plan with { Executable = TerminalCommandEnvironment.PowerShell,
            Arguments = ["-NoProfile", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapper))],
            ShowVerifiedIndicator = false, Method = plan.Method + " ? UAC (separate elevated window)" };
    }
}
