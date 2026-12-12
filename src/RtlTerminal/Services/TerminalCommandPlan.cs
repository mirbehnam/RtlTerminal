using System.IO;

namespace RtlTerminal;

internal record CommandPlan(Guid OperationId, string Executable, string[] Arguments, string WorkingDirectory,
    string Environment, string Title, string Method)
{
    internal Func<CancellationToken, Task<bool>>? Verify { get; init; }
    internal string? VerifiedTitle { get; init; }
    internal string? ResultDirectory { get; init; }
    internal Func<int, string>? ExitTitle { get; init; }
    internal bool ShowVerifiedIndicator { get; init; } = true;
    internal bool StartInBackground { get; init; }
    internal bool CloseOnVerifiedSuccess { get; init; }
    internal bool ActivateOnFailure { get; init; }
    internal static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    public string Command => "& " + Quote(Executable) + " " + string.Join(" ", Arguments.Select(Quote));
}
internal record CommandResult(int? ExitCode, bool Cancelled, string? Error = null, bool? Verified = null);
internal delegate Task<CommandResult> TerminalCommandHost(CommandPlan plan, CancellationToken cancellation);

internal static class TerminalCommandEnvironment
{
    internal static string PathIdentity(string value) => string.Join(";", value.Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(p => System.Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')).TrimEnd('\\').ToUpperInvariant()).Distinct(StringComparer.OrdinalIgnoreCase));
    internal static string PowerShell => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
    internal static string EffectivePath => string.Join(";", new[] { Environment.GetEnvironmentVariable("PATH"),
        Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User), Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) });
}
