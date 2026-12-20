using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private static async Task CheckCodexPasteLive()
    {
        var package = CodexDaemonRepair.FindInstalledPackage(null) ?? throw new Exception("Installed Codex package not found.");
        var root = Path.GetFullPath(Path.Combine("artifacts", "codex-paste-live-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        var results = new List<object>();
        var checkedKeys = false;
        foreach (var repetitions in new[] { 150, 6000 })
        {
            var work = Path.Combine(root, repetitions.ToString());
            Directory.CreateDirectory(work);
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in new[] { "PATH", "SystemRoot", "WINDIR", "ComSpec", "PATHEXT", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS" })
                if (Environment.GetEnvironmentVariable(name) is { } value) environment[name] = value;
            foreach (var name in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "CODEX_HOME" })
            {
                environment[name] = Path.Combine(work, name.ToLowerInvariant());
                Directory.CreateDirectory(environment[name]);
            }
            environment["DO_NOT_TRACK"] = "1";
            environment["OTEL_SDK_DISABLED"] = "true";
            await File.WriteAllTextAsync(Path.Combine(environment["CODEX_HOME"], "config.toml"), $$"""
                model_provider = "rtl_local"
                model = "rtl-local"
                check_for_update_on_startup = false
                [model_providers.rtl_local]
                name = "RTL Local Paste Test"
                base_url = "http://127.0.0.1:9/v1"
                wire_api = "responses"
                requires_openai_auth = false
                [projects.{{JsonSerializer.Serialize(work)}}]
                trust_level = "trusted"
                """);
            using var session = new ConPtySession(114, 28);
            var buffer = new TerminalBuffer(114, 28);
            session.Start(ShellPath.WindowsArgument(Path.Combine(package, "bin", "codex.exe")) +
                " --no-daemon --no-alt-screen -c check_for_update_on_startup=false", work, environment);
            var reader = Task.Run(() =>
            {
                var bytes = new byte[16384];
                var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
                var decoder = Encoding.UTF8.GetDecoder();
                try
                {
                    int count;
                    while ((count = session.Read(bytes)) > 0)
                    {
                        var frame = buffer.Process(new string(chars, 0, decoder.GetChars(bytes, 0, count, chars, 0)));
                        foreach (var response in frame.Responses) session.Write(response);
                    }
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            });
            try
            {
                var ready = Stopwatch.StartNew();
                while (!buffer.CaptureSnapshot().Modes.BracketedPaste && ready.Elapsed < TimeSpan.FromSeconds(15))
                    await Task.Delay(40);
                if (!buffer.CaptureSnapshot().Modes.BracketedPaste) throw new Exception("Codex did not enable bracketed paste.");
                // The CLI enables 2004 before completing its console initialization.
                await Task.Delay(4000);
                var win32Active = buffer.Win32Input;
                if (!win32Active) throw new Exception("Codex did not enable Win32 input mode (DEC 9001).");

                if (!checkedKeys)
                {
                    checkedKeys = true;
                    // Verify normal ASCII + Persian typing, Backspace, Shift+Enter, and Ctrl+C work in Win32 input mode.
                    await session.WriteInputAsync(TerminalInputEncoding.Text("Hi سلامx"), false, default);
                    await session.WriteInputAsync(TerminalInputEncoding.Key("\x7f", Key.Back, ModifierKeys.None), false, default);
                    await session.WriteInputAsync(TerminalInputEncoding.Key("\x1b[13;2u", Key.Enter, ModifierKeys.Shift), false, default);
                    await session.WriteInputAsync(TerminalInputEncoding.Text("next"), false, default);
                    var keyWait = Stopwatch.StartNew();
                    string keyScreen = "";
                    while (keyWait.Elapsed < TimeSpan.FromSeconds(5))
                    {
                        keyScreen = string.Join("\n", buffer.CaptureSnapshot().Lines.Select(l => l.Text));
                        if (keyScreen.Contains("Hi سلام") && keyScreen.Contains("next") && !keyScreen.Contains("سلامx")) break;
                        await Task.Delay(30);
                    }
                    await File.WriteAllTextAsync(Path.Combine(work, "keys-screen.txt"), keyScreen);
                    if (!keyScreen.Contains("Hi سلام") || !keyScreen.Contains("next") || keyScreen.Contains("سلامx") || keyScreen.Contains("Working ("))
                        throw new Exception("Win32 input typing/Backspace/Shift+Enter failed in Codex. " + work);
                    // Clear the composer with Ctrl+C and verify it becomes empty before paste benchmark.
                    await session.WriteInputAsync(TerminalInputEncoding.Key("\x03", Key.C, ModifierKeys.Control), false, default);
                    var clearWait = Stopwatch.StartNew();
                    while (clearWait.Elapsed < TimeSpan.FromSeconds(3))
                    {
                        keyScreen = string.Join("\n", buffer.CaptureSnapshot().Lines.Select(l => l.Text));
                        if (!keyScreen.Contains("Hi سلام") && !keyScreen.Contains("next")) break;
                        await Task.Delay(30);
                    }
                    if (keyScreen.Contains("Hi سلام") || keyScreen.Contains("next"))
                        throw new Exception("Win32 input Ctrl+C did not clear the Codex composer. " + work);
                    Console.WriteLine("PASS Codex Win32 input mode (DEC 9001): ASCII + Persian typing, Backspace, Shift+Enter newline, Ctrl+C clear");
                }

                // Use real Windows clipboard CRLF line endings through TerminalInputEncoding.Paste.
                var rawClipboard = string.Concat(Enumerable.Repeat("English فارسی العربية. Review this sample.\r\n", repetitions));
                var payload = TerminalInputEncoding.Paste(rawClipboard, buffer.QuickInputMode.BracketedPaste);
                var expectedChars = payload.Length - "\x1b[200~".Length - "\x1b[201~".Length;
                var watch = Stopwatch.StartNew();
                var transfer = session.WriteInputAsync(payload, false, default);
                var queuedMs = watch.Elapsed.TotalMilliseconds;
                var written = await transfer;
                var transferMs = watch.Elapsed.TotalMilliseconds;
                Console.WriteLine($"Codex transfer: {expectedChars} chars; queued {queuedMs:F1} ms, transferred {transferMs:F1} ms; success={written.Success}");
                if (!written.Success || written.EnterAttempted) throw new Exception("Codex paste transfer failed or submitted a prompt.");
                string screen = "";
                while (watch.Elapsed < TimeSpan.FromSeconds(15))
                {
                    screen = string.Join("\n", buffer.CaptureSnapshot().Lines.Select(l => l.Text));
                    if (screen.Contains($"Pasted Content {expectedChars} chars")) break;
                    await Task.Delay(30);
                }
                await File.WriteAllTextAsync(Path.Combine(work, "screen.txt"), screen);
                if (!screen.Contains($"Pasted Content {expectedChars} chars") || screen.Contains("Queued follow-up") || screen.Contains("Working ("))
                    throw new Exception("Codex did not preserve the full unsubmitted paste. " + work);
                var elapsedMs = watch.Elapsed.TotalMilliseconds;
                results.Add(new { Characters = expectedChars, Bytes = Encoding.UTF8.GetByteCount(payload), QueuedMs = queuedMs, TransferMs = transferMs, VisibleMs = elapsedMs });
                Console.WriteLine($"PASS Codex native paste {expectedChars} chars: queue {queuedMs:F1} ms, pipe {transferMs:F1} ms, visible {elapsedMs:F1} ms; no submission");
            }
            finally
            {
                session.Dispose();
                await reader.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        await File.WriteAllTextAsync(Path.Combine(root, "timings.json"), JsonSerializer.Serialize(results));
        Console.WriteLine("Paste evidence: " + root);
    }
}
