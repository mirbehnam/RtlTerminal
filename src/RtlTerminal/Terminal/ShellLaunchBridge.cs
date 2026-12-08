using System.IO;
using System.Text.Json;

namespace RtlTerminal;

// Session-only PSReadLine integration. No profile files or persistent key bindings
// are modified. The shell, not keyboard-history guesses, authorizes reuse atomically.
internal static class ShellLaunchBridge
{
    internal const string Trigger = "\x1b[24;7~"; // Ctrl+Alt+F12: reserved only when unbound.
    internal static string RequestPath(string token) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Launch", token + ".json");
    internal static string Bootstrap(string token)
    {
        if (!Guid.TryParseExact(token, "N", out _)) throw new ArgumentException("Invalid shell bridge token.");
        return "try { if ($function:PSConsoleHostReadLine) { " +
            "$global:__rtlLaunchUsed=$false; $global:__rtlLaunchInitialized=$false; $global:__rtlLaunchReadLine=$function:PSConsoleHostReadLine; " +
            "function global:PSConsoleHostReadLine { if (!$global:__rtlLaunchInitialized) { $global:__rtlLaunchInitialized=$true; try { " +
            "$bound=[Microsoft.PowerShell.PSConsoleReadLine]::GetKeyHandlers($true,$false); if (!($bound.Key -contains 'Ctrl+Alt+F12')) { " +
            "[Microsoft.PowerShell.PSConsoleReadLine]::SetKeyHandler([string[]]@('Ctrl+Alt+F12'), [System.Action[System.Nullable[System.ConsoleKeyInfo],System.Object]]{ " +
            "$p=" + CommandPlan.Quote(RequestPath(token)) + "; if (!(Test-Path -LiteralPath $p)) {return}; $r=$null; try { " +
            "$r=[IO.File]::ReadAllText($p) | ConvertFrom-Json; [IO.File]::Delete($p); " +
            "if ($r.id -notmatch '^[a-f0-9]{32}$' -or [DateTime]::UtcNow.Ticks -gt [long]$r.expires) {return}; " +
            "$line=$null; $cursor=0; [Microsoft.PowerShell.PSConsoleReadLine]::GetBufferState([ref]$line,[ref]$cursor); " +
            "$outcome='refused'; if (!$global:__rtlLaunchUsed -and $line.Length -eq 0) { " +
            "$global:__rtlLaunchUsed=$true; [Microsoft.PowerShell.PSConsoleReadLine]::Insert([string]$r.command); [Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine(); $outcome='accepted' }; " +
            "[Console]::Write(([char]27).ToString()+']633;P;RtlLaunchResult='+$r.id+':'+$outcome+[char]7) " +
            "} catch { if ($null -ne $r) {[Console]::Write(([char]27).ToString()+']633;P;RtlLaunchResult='+$r.id+':uncertain'+[char]7)} } }, 'RtlLaunch', 'Session launch handoff'); " +
            "$global:__rtlLaunchReady=" + CommandPlan.Quote(token) + "; " + ReadySignal + " } } catch { } }; " +
            "$line=& $global:__rtlLaunchReadLine; if (![string]::IsNullOrWhiteSpace($line)) {$global:__rtlLaunchUsed=$true; [Console]::Write(([char]27).ToString()+']633;P;RtlLaunchUsed=" + token + "'+[char]7)}; $line }; } } catch { }; ";
    }
    internal const string ReadySignal = "if ($global:__rtlLaunchReady) {[Console]::Write(([char]27).ToString()+']633;P;RtlLaunchReady='+$global:__rtlLaunchReady+[char]7)}; ";

    internal static async Task<string> RequestAsync(string token, TerminalBuffer buffer, ConPtySession session, string command,
        Func<bool> stillValid, CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString("N");
        var path = RequestPath(token);
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Report(string operation, string outcome) { if (operation == id) response.TrySetResult(outcome); }
        buffer.ShellLaunchReported += Report;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { id, command, expires = DateTime.UtcNow.AddSeconds(8).Ticks }), ct);
            if (!stillValid()) return "refused";
            var sent = await session.WriteInputAsync(Trigger, false, ct);
            if (!sent.Success) return sent.MayHaveWritten ? "uncertain" : "refused";
            try { return await response.Task.WaitAsync(TimeSpan.FromSeconds(5), ct); }
            catch (TimeoutException) { return "uncertain"; } // Never launch twice after an ambiguous handoff.
        }
        finally
        {
            buffer.ShellLaunchReported -= Report;
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("Shell launch cleanup: {0}", ex.GetType().Name); }
        }
    }
}
