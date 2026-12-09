using System.IO;
using System.Text;

namespace RtlTerminal;

internal sealed class TerminalCommandScript : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private readonly TaskCompletionSource<int> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string directory;
    internal string CommandLine { get; }
    internal Task<int> Completion => completion.Task;
    internal TerminalCommandScript(CommandPlan plan)
    {
        directory = Path.Combine(plan.ResultDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Operations"), plan.OperationId.ToString("N"));
        Directory.CreateDirectory(directory);
        var result = Path.Combine(directory, "exit.txt");
        watcher = new FileSystemWatcher(directory, "exit.txt") { EnableRaisingEvents = true };
        watcher.Renamed += (_, _) => Read(); watcher.Created += (_, _) => Read();
        watcher.Error += (_, _) => completion.TrySetException(new IOException("Operation completion monitoring failed."));
        void Read()
        {
            try { if (int.TryParse(File.ReadAllText(result), out var code)) completion.TrySetResult(code); }
            catch (IOException ex) { completion.TrySetException(ex); }
        }
        // Only local provider-generated arguments are encoded; network metadata is never executable.
        var script = "$global:LASTEXITCODE=0; $rtlCode=1; try { $env:PATH=" + CommandPlan.Quote(TerminalCommandEnvironment.EffectivePath) + "; " + plan.Command +
            "; if ($null -ne $LASTEXITCODE) {$rtlCode=[int]$LASTEXITCODE} elseif ($?) {$rtlCode=0} } catch { Write-Error $_; $rtlCode=1 } finally {" +
            " [IO.File]::WriteAllText(" + CommandPlan.Quote(result + ".tmp") + ", [string]$rtlCode); [IO.File]::Move(" + CommandPlan.Quote(result + ".tmp") + "," + CommandPlan.Quote(result) + ") }";
        CommandLine = "\"" + TerminalCommandEnvironment.PowerShell + "\" -NoLogo -NoProfile -NoExit -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
    }
    public void Dispose()
    {
        watcher.Dispose();
        try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
