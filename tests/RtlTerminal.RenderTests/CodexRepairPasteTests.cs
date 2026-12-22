using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private static async Task CheckCodexRepairAndPaste()
    {
        var root = Path.Combine(Path.GetTempPath(), "rtl-codex-repair-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "package");
        var home = Path.Combine(root, "home");
        var current = Path.Combine(home, "packages", "app-server-daemon", "current");
        Directory.CreateDirectory(Path.Combine(source, "bin"));
        Directory.CreateDirectory(Path.Combine(source, "codex-path"));
        Directory.CreateDirectory(Path.Combine(source, "codex-resources"));
        await File.WriteAllBytesAsync(Path.Combine(source, "bin", "codex.exe"), Encoding.UTF8.GetBytes("MZfixture"));
        await File.WriteAllTextAsync(Path.Combine(source, "codex-package.json"), JsonSerializer.Serialize(new
        {
            layoutVersion = 1, version = "0.179.0", target = "x86_64-pc-windows-msvc", variant = "codex",
            entrypoint = "bin/codex.exe", resourcesDir = "codex-resources", pathDir = "codex-path"
        }));
        await File.WriteAllTextAsync(Path.Combine(source, "codex-resources", "notice.txt"), "runtime notice");
        Directory.CreateDirectory(current);
        var personal = Path.Combine(home, "sessions", "preserve.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(personal)!);
        await File.WriteAllTextAsync(personal, "untouched history");
        var config = Path.Combine(home, "config.toml");
        await File.WriteAllTextAsync(config, "untouched settings");
        var daemonStateDir = Path.Combine(home, "app-server-daemon");
        var controlDir = Path.Combine(home, "app-server-control");
        Directory.CreateDirectory(daemonStateDir);
        Directory.CreateDirectory(controlDir);
        var daemonSettings = Path.Combine(daemonStateDir, "settings.json");
        await File.WriteAllTextAsync(daemonSettings, "{\"mode\":\"persistent\"}");
        var stalePid = Path.Combine(daemonStateDir, "daemon.pid");
        var staleUpdaterPid = Path.Combine(daemonStateDir, "daemon-updater.pid");
        await File.WriteAllTextAsync(stalePid, "{\"pid\":999999}");
        await File.WriteAllTextAsync(staleUpdaterPid, "{\"pid\":999998}");
        var staleSock = Path.Combine(controlDir, "app-server-control.sock");
        await File.WriteAllBytesAsync(staleSock, []);
        var original = Path.Combine(current, "original.txt");
        await File.WriteAllTextAsync(original, "old runtime");
        try
        {
            var identity = CodexDaemonRepair.Inspect(source);
            async Task Reject(Func<Task> action)
            {
                try { await action(); }
                catch (Exception ex) when (ex is IOException or OperationCanceledException) { return; }
                throw new Exception("An unsafe daemon repair was accepted.");
            }
            if (CodexDaemonRepair.FindStalePidFiles(home).Length != 2)
                throw new Exception("Stale Codex PID files were not detected.");
            await Reject(() => CodexDaemonRepair.RepairAsync(home, source, identity, default, () => true));
            foreach (var stage in new[] { "prepared", "backup", "publish" })
            {
                await Reject(() => CodexDaemonRepair.RepairAsync(home, source, identity, default, () => false,
                    checkpoint: point => { if (point == stage) throw new IOException("Injected publish failure."); }));
                if (File.ReadAllText(original) != "old runtime") throw new Exception("Repair rollback lost the previous server.");
            }
            using (var stop = new CancellationTokenSource())
                await Reject(() => CodexDaemonRepair.RepairAsync(home, source, identity, stop.Token, () => false,
                    checkpoint: point => { if (point == "backup") stop.Cancel(); }));
            var repairMessage = await CodexDaemonRepair.RepairAsync(home, source, identity, default, () => false);
            if (CodexDaemonRepair.IsLink(current) || CodexDaemonRepair.Inspect(current) != identity ||
                Directory.GetDirectories(Path.GetDirectoryName(current)!, "current.rtl-backup-*").Length != 1 ||
                File.Exists(stalePid) || File.Exists(staleUpdaterPid) || File.Exists(staleSock) ||
                File.ReadAllText(daemonSettings) != "{\"mode\":\"persistent\"}" ||
                File.ReadAllText(personal) != "untouched history" || File.ReadAllText(config) != "untouched settings")
                throw new Exception("Codex repair failed to clean stale runtime files or preserve user data. " + repairMessage);

            // Verify repair replaces an actual NTFS junction (untrusted mount point case) and rolls back cleanly.
            var junctionHome = Path.Combine(root, "junction-home");
            var junctionTarget = Path.Combine(root, "junction-target");
            var junctionParent = Path.Combine(junctionHome, "packages", "app-server-daemon");
            var junctionCurrent = Path.Combine(junctionParent, "current");
            Directory.CreateDirectory(junctionTarget);
            Directory.CreateDirectory(junctionParent);
            await File.WriteAllTextAsync(Path.Combine(junctionTarget, "keep.txt"), "junction target data");
            var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionCurrent}\" \"{junctionTarget}\"")
            { CreateNoWindow = true, UseShellExecute = false })!;
            await mklink.WaitForExitAsync();
            if (mklink.ExitCode != 0 || !CodexDaemonRepair.IsLink(junctionCurrent))
                throw new Exception("Could not create test NTFS junction.");
            await Reject(() => CodexDaemonRepair.RepairAsync(junctionHome, source, identity, default, () => false,
                checkpoint: point => { if (point == "publish") throw new IOException("Injected junction rollback."); }));
            if (!CodexDaemonRepair.IsLink(junctionCurrent))
                throw new Exception("Junction rollback did not restore the previous entry.");
            await CodexDaemonRepair.RepairAsync(junctionHome, source, identity, default, () => false);
            if (CodexDaemonRepair.IsLink(junctionCurrent) || CodexDaemonRepair.Inspect(junctionCurrent) != identity ||
                File.ReadAllText(Path.Combine(junctionTarget, "keep.txt")) != "junction target data")
                throw new Exception("Junction repair failed to materialize physical directory or damaged junction target.");

            CheckWin32InputAndPasteEncoding();
            await CheckOpenCodeRepairAndInstall(root);

            var inputPath = Path.Combine(root, "input.bin");
            using var session = new ConPtySession(80, 20);
            var field = typeof(ConPtySession).GetField("_inputWriter", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var pipe = (FileStream)field.GetValue(session)!;
            using var stream = new PausedPasteStream(inputPath);
            field.SetValue(session, stream);
            try
            {
                var text = string.Concat(Enumerable.Repeat("English فارسی العربية\r\n", 6000));
                var payload = TerminalInputEncoding.Paste(text, true);
                var watch = Stopwatch.StartNew();
                var sent = session.WriteInputAsync(payload, false, default);
                if (!stream.Entered.Wait(TimeSpan.FromSeconds(3))) throw new Exception("Paste writer did not start.");
                session.Write("KEY_AFTER_PASTE");
                var response = session.WriteInputAsync("RESPONSE_AFTER_KEY", false, default);
                using var cancelled = new CancellationTokenSource();
                var stopped = session.WriteInputAsync("DO_NOT_SUBMIT", true, cancelled.Token);
                cancelled.Cancel();
                if (watch.ElapsedMilliseconds > 1500 || sent.IsCompleted || response.IsCompleted)
                    throw new Exception("Terminal input blocked the caller or reordered writes.");
                stream.Release.Set();
                if (!(await sent.WaitAsync(TimeSpan.FromSeconds(5))).Success ||
                    !(await response.WaitAsync(TimeSpan.FromSeconds(5))).Success ||
                    (await stopped).MayHaveWritten) throw new Exception("Queued input completion or cancellation failed.");
                stream.Position = 0;
                using var received = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                if (received.ReadToEnd() != payload + "KEY_AFTER_PASTE" + "RESPONSE_AFTER_KEY")
                    throw new Exception("Large paste was truncated, interleaved or submitted.");
                Console.WriteLine($"PASS {Encoding.UTF8.GetByteCount(payload)} paste bytes, FIFO keyboard/protocol input, asynchronous writes and cancellation");
            }
            finally { stream.Release.Set(); field.SetValue(session, pipe); }
            CheckFailedQuickInputWrite();
            Console.WriteLine("PASS Codex daemon backup, junction replacement, stale PID/socket cleanup, rollback and Win32 input encoding");
        }
        finally
        {
            var junctionParentDir = Path.Combine(root, "junction-home", "packages", "app-server-daemon");
            if (Directory.Exists(junctionParentDir))
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(junctionParentDir))
                    if (CodexDaemonRepair.IsLink(entry)) Directory.Delete(entry, false);
            }
            Directory.Delete(root, true);
        }
    }

    private static void CheckWin32InputAndPasteEncoding()
    {
        var buffer = new TerminalBuffer(80, 20);
        var queryOff = buffer.Process("\x1b[?9001$p");
        if (buffer.Win32Input || !queryOff.Responses.Contains("\x1b[?9001;2$y"))
            throw new Exception("DECRQM 9001 disabled reply was incorrect.");
        var queryOn = buffer.Process("\x1b[?9001h\x1b[?9001$p");
        if (!buffer.Win32Input || !queryOn.Modes.Win32Input || !queryOn.Responses.Contains("\x1b[?9001;1$y"))
            throw new Exception("DECRQM 9001 enabled reply was incorrect.");
        var queryReset = buffer.Process("\x1b[?9001l\x1b[?9001$p");
        if (buffer.Win32Input || queryReset.Modes.Win32Input || !queryReset.Responses.Contains("\x1b[?9001;2$y"))
            throw new Exception("DECRQM 9001 reset reply was incorrect.");

        var shiftEnter = TerminalInputEncoding.Key("\x1b[13;2u", Key.Enter, ModifierKeys.Shift);
        if (!shiftEnter.Contains(";13;1;16;1_") || !shiftEnter.Contains(";13;0;16;1_"))
            throw new Exception("Win32 Shift+Enter encoding was incorrect: " + shiftEnter);
        var ctrlC = TerminalInputEncoding.Key("\x03", Key.C, ModifierKeys.Control);
        if (!ctrlC.StartsWith("\x1b[67;") || !ctrlC.Contains(";3;1;8;1_") || !ctrlC.Contains(";3;0;8;1_"))
            throw new Exception("Win32 Ctrl+C encoding was incorrect: " + ctrlC);
        var altSpace = TerminalInputEncoding.Key("\x1b ", Key.Space, ModifierKeys.Alt);
        if (!altSpace.StartsWith("\x1b[32;") || !altSpace.Contains(";32;1;2;1_"))
            throw new Exception("Win32 Alt+Space encoding was incorrect: " + altSpace);
        var ctrlSpace = TerminalInputEncoding.Key("\0", Key.Space, ModifierKeys.Control);
        if (!ctrlSpace.StartsWith("\x1b[32;") || !ctrlSpace.Contains(";0;1;8;1_"))
            throw new Exception("Win32 Ctrl+Space encoding was incorrect: " + ctrlSpace);
        var leftArrow = TerminalInputEncoding.Key("\x1b[D", Key.Left, ModifierKeys.None);
        if (!leftArrow.StartsWith("\x1b[37;") || !leftArrow.Contains(";0;1;256;1_"))
            throw new Exception("Win32 Left arrow enhanced encoding was incorrect: " + leftArrow);
        var persianAndEmoji = TerminalInputEncoding.Text("س😀");
        if (!persianAndEmoji.Contains($"\x1b[0;0;{(int)'س'};1;0;1_") || !persianAndEmoji.Contains("\x1b[0;0;55357;1;0;1_") || !persianAndEmoji.Contains("\x1b[0;0;56832;1;0;1_"))
            throw new Exception("Win32 Unicode/surrogate encoding was incorrect: " + persianAndEmoji);

        var safeBracketed = TerminalInputEncoding.Paste("line1\r\nline2\rline3\t\x1b[201~evil\0end", true);
        if (safeBracketed != "\x1b[200~line1\nline2\nline3\t[201~evilend\x1b[201~")
            throw new Exception("Bracketed paste sanitization failed: " + safeBracketed);
        var unbracketed = TerminalInputEncoding.Paste("a\r\nb\nc", false);
        if (unbracketed != "a\rb\rc")
            throw new Exception("Unbracketed paste newline normalization failed.");
    }

    private static async Task CheckOpenCodeRepairAndInstall(string root)
    {
        var opencodeDef = AgentCatalog.All.Single(d => d.Id == "opencode");
        var notInstalled = new AgentSnapshot("opencode", "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow);
        if (!AgentUpdates.Supports(opencodeDef, notInstalled, null, AgentAction.Install))
            throw new Exception("OpenCode should support one-click npm Install on Windows when not installed.");

        var fakeNpm = Path.Combine(root, "npm-prefix");
        var scopeDir = Path.Combine(fakeNpm, "node_modules", "@opencode");
        var orphanDir = Path.Combine(scopeDir, ".cli-ENInYeqk");
        var pkgDir = Path.Combine(scopeDir, "cli");
        var unrelatedDir = Path.Combine(fakeNpm, "node_modules", "keep-pkg");
        Directory.CreateDirectory(orphanDir);
        Directory.CreateDirectory(pkgDir);
        Directory.CreateDirectory(unrelatedDir);
        var orphanShim1 = Path.Combine(fakeNpm, ".opencode-A12A3Mk9");
        var orphanShim2 = Path.Combine(fakeNpm, ".opencode.cmd-pWwG70lw");
        var orphanShim3 = Path.Combine(fakeNpm, ".opencode.ps1-ykIM1xa8");
        var unrelatedFile = Path.Combine(fakeNpm, "keep.cmd");
        await File.WriteAllTextAsync(orphanShim1, "stale");
        await File.WriteAllTextAsync(orphanShim2, "stale");
        await File.WriteAllTextAsync(orphanShim3, "stale");
        await File.WriteAllTextAsync(unrelatedFile, "keep");

        var before = OpenCodeRepair.Inspect(fakeNpm);
        if (!before.HasAnyState || !before.Broken || !before.MissingCommand ||
            before.OrphanShims.Length != 3 || before.OrphanDirectories.Length != 1)
            throw new Exception("OpenCode incomplete update state was not detected accurately.");

        // Reject repair when OpenCode is running.
        try
        {
            await OpenCodeRepair.RepairAsync(fakeNpm, default, openCodeRunning: () => true);
            throw new Exception("OpenCode repair should refuse when opencode is running.");
        }
        catch (IOException) { }

        var commands = new List<string>();
        var resultMessage = await OpenCodeRepair.RepairAsync(
            fakeNpm,
            default,
            openCodeRunning: () => false,
            runProcess: async (_, args, _) =>
            {
                commands.Add(string.Join(" ", args));
                if (args.Contains("install"))
                {
                    await File.WriteAllTextAsync(Path.Combine(fakeNpm, "opencode.cmd"), "@echo off\r\n");
                    return (0, "added 1 package");
                }
                if (args.Contains("--version")) return (0, "2.6.6");
                return (0, "");
            });

        var after = OpenCodeRepair.Inspect(fakeNpm);
        if (after.Broken || after.MissingCommand || after.OrphanShims.Length != 0 || after.OrphanDirectories.Length != 0 ||
            !File.Exists(unrelatedFile) || !Directory.Exists(unrelatedDir) ||
            !commands.Any(c => c == "install --global @opencode/cli@latest") ||
            !resultMessage.Contains("2.6.6", StringComparison.Ordinal))
            throw new Exception("OpenCode repair failed to clean leftovers, install @opencode/cli@latest, or preserve unrelated files: " + resultMessage);
        Console.WriteLine("PASS OpenCode incomplete-update detection, running-process guard, orphan cleanup, @opencode/cli@latest install and verification");
    }

    private sealed class PausedPasteStream(string path) : FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite)
    {
        internal readonly ManualResetEventSlim Entered = new();
        internal readonly ManualResetEventSlim Release = new();
        public override void Write(byte[] buffer, int offset, int count)
        {
            Entered.Set();
            if (!Release.Wait(TimeSpan.FromSeconds(10))) throw new IOException("Fixture release timed out.");
            base.Write(buffer, offset, count);
        }
    }
}
