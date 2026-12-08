using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private static async Task BenchmarkShellLaunch()
    {
        var results = new List<object>();
        for (var run = 1; run <= 3; run++)
        foreach (var integrated in new[] { false, true })
        {
            var factory = typeof(MainWindow).GetMethod(integrated ? "GetProfileCommandWithLaunch" : "GetProfileCommand", BindingFlags.Static | BindingFlags.NonPublic)!;
            var profile = Enum.Parse(factory.GetParameters()[0].ParameterType, "PowerShell");
            var args = integrated ? new object?[] { profile, false, null, null, Guid.NewGuid().ToString("N") } : [profile, false, null, null];
            var command = (string)factory.Invoke(null, args)!;
            var terminal = new TerminalBuffer(100, 30); var session = new ConPtySession(100, 30);
            var ready = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstPrompt = 0.0;
            var clock = System.Diagnostics.Stopwatch.StartNew(); session.Start(command, Path.GetTempPath());
            var reader = Task.Run(() =>
            {
                try
                {
                    var decoder = Encoding.UTF8.GetDecoder(); var bytes = new byte[8192]; var chars = new char[8192]; int count; var raw = new StringBuilder(); var sent = false;
                    while ((count = session.Read(bytes)) > 0)
                    {
                        var output = new string(chars, 0, decoder.GetChars(bytes, 0, count, chars, 0));
                        terminal.Process(output); raw.Append(output);
                        var prompts = System.Text.RegularExpressions.Regex.Matches(raw.ToString(), System.Text.RegularExpressions.Regex.Escape("\x1b]133;B")).Count;
                        if (!sent && prompts >= 1) { firstPrompt = clock.Elapsed.TotalMilliseconds; sent = true; session.Write("\r"); }
                        if (prompts >= 2) ready.TrySetResult(clock.Elapsed.TotalMilliseconds);
                    }
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            });
            try
            {
                var elapsed = await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
                results.Add(new { run, integrated, firstPromptMs = firstPrompt, acceptedEmptyLineMs = elapsed });
                Console.WriteLine($"Shell run {run}, bridge={integrated}: prompt {firstPrompt:F2} ms; empty-line roundtrip {elapsed:F2} ms");
            }
            finally { await Task.Run(session.Dispose); await reader.WaitAsync(TimeSpan.FromSeconds(10)); }
        }
        Directory.CreateDirectory("artifacts/ai-smart-benchmark");
        await File.WriteAllTextAsync("artifacts/ai-smart-benchmark/shell-prompts.json", System.Text.Json.JsonSerializer.Serialize(results));
    }
    private sealed class LaunchFixtureProvider(string path) : IAgentProvider
    {
        internal int Calls;
        internal bool Available = true;
        internal bool Malformed;
        public AgentDefinition Definition => AgentCatalog.All[0];
        public Task<AgentSnapshot> DetectAsync(string environment, string? custom, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested(); Interlocked.Increment(ref Calls);
            if (Malformed) return Task.FromResult(new AgentSnapshot(Definition.Id, environment, AgentState.Installed, [new("relative.exe", "1.0.0", "Unknown", true)], DateTimeOffset.UtcNow));
            return Task.FromResult(new AgentSnapshot(Definition.Id, environment, Available ? AgentState.Installed : AgentState.NotInstalled,
                Available ? [new(environment == "Windows" ? path : "/home/user/bin/codex", "1.2.3", "Unknown", true)] : [], DateTimeOffset.UtcNow));
        }
    }
    private static async Task CheckAgentLaunchCore()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rtl-launch-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var executable = Path.Combine(directory, "agent's & executable.exe"); await File.WriteAllTextAsync(executable, "fixture");
            var provider = new LaunchFixtureProvider(executable);
            using (var first = new AgentManager(directory, [provider])) await first.DetectAsync("codex", "Windows", null, default);
            using var manager = new AgentManager(directory, [provider]);
            var calls = provider.Calls;
            var cached = await manager.CachedAsync("Windows", default);
            if (provider.Calls != calls || cached.Single().Installations[0].Path != executable || manager.MemorySnapshot.Count != 1)
                throw new Exception("Persistent data must be served before provider revalidation.");
            await manager.PrepareOnceAsync(default); await manager.PrepareOnceAsync(default);
            if (provider.Calls != calls) throw new Exception("Valid-cache preparation must not spawn provider processes or repeat.");
            var target = AgentLaunch.Targets(manager.MemorySnapshot).Single();
            if (target.Installation.Method != "Unknown") throw new Exception("Runnable unknown-method installations must be launchable.");
            var changed = false; manager.Changed += () => changed = true;
            provider.Available = false;
            try { await AgentLaunch.ValidateAsync(manager, target, default); throw new Exception("Stale launch target was accepted."); }
            catch (IOException) { }
            if (!changed || AgentLaunch.Targets(manager.MemorySnapshot).Length != 0) throw new Exception("Revalidation must invalidate the shared menu snapshot.");
            foreach (var source in new[] { "Windows", "Ubuntu", "Debian" })
            foreach (var destination in new[] { "Windows", "Ubuntu", "Debian" })
            foreach (var ready in new[] { true, false })
            foreach (var same in new[] { true, false })
                if (AgentLaunch.CanReuse(true, same, ready, true, false, source, destination) != (same && ready && source == destination))
                    throw new Exception("Smart launch environment/readiness policy is incorrect.");
            if (AgentLaunch.CanReuse(false, true, true, true, false, "Windows", "Windows") || AgentLaunch.CanReuse(true, true, true, false, false, "Windows", "Windows") ||
                AgentLaunch.CanReuse(true, true, true, true, true, "Windows", "Windows")) throw new Exception("Busy, stale-environment and internal tabs must never be reused.");
            if (!AgentLaunch.CanReuseCommandPrompt(true, true, false, "Windows") || AgentLaunch.CanReuseCommandPrompt(true, true, false, "Ubuntu") ||
                AgentLaunch.CanReuseCommandPrompt(true, false, false, "Windows") || AgentLaunch.CanReuseCommandPrompt(true, true, true, "Windows"))
                throw new Exception("Explicit CMD reuse must preserve environment, identity and operation guards.");
            if (!AgentLaunch.WindowsCommand(target).Contains("-EncodedCommand") || AgentLaunch.PowerShellInput(target) != "& '" + executable.Replace("'", "''") + "'")
                throw new Exception("Launch paths must be quoted as arguments, not executable shell fragments.");
            provider.Malformed = true;
            var invalid = await manager.DetectAsync("codex", "Windows", null, default);
            if (invalid.State != AgentState.Unknown || AgentLaunch.Targets(manager.MemorySnapshot).Length != 0)
                throw new Exception("Malformed provider/cache paths must fail closed without affecting the main terminal.");
            Console.WriteLine("PASS cache-first persistence, one-shot offline warmup, unknown-method launch, stale-target invalidation and smart-launch policy matrix");
        }
        finally { Directory.Delete(directory, true); }
        foreach (var scenario in new[] { "pristine", "erased", "dirty", "executed", "raced" }) await CheckShellLaunchBridge(scenario, "PowerShell");
        if (ShellProfiles.IsPowerShell7Available)
            foreach (var scenario in new[] { "pristine", "erased", "dirty", "executed", "raced" }) await CheckShellLaunchBridge(scenario, "PowerShell7");
        else Console.WriteLine("SKIP live PowerShell 7 shell bridge: not installed");
    }

    private static void CheckAgentLaunchUi()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
        var directory = Path.Combine(Path.GetTempPath(), "rtl-launch-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var invocations = Path.Combine(directory, "invocations.txt");
        var executable = Path.Combine(directory, "fixture.cmd"); File.WriteAllText(executable, "@echo off\r\necho invocation>>\"" + invocations + "\"\r\necho AGENT-LAUNCH-UI-FIXTURE\r\nexit /b 0\r\n");
        var provider = new LaunchFixtureProvider(executable);
        using var manager = new AgentManager(directory, [provider]);
        var window = new MainWindow();
        var oldContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(window.Dispatcher));
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Pump(Task task)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timeout.Tick += (_, _) => { timeout.Stop(); frame.Continue = false; };
            task.ContinueWith(_ => window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
            timeout.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); timeout.Stop();
            if (!task.IsCompleted) throw new Exception("Smart-launch UI test timed out."); task.GetAwaiter().GetResult();
            window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        }
        var changed = typeof(MainWindow).GetMethod("AiMenuChanged", flags)!.CreateDelegate<Action>(window);
        try
        {
            var history = typeof(MainWindow).GetField("_directoryHistory", flags)!.GetValue(window)!;
            history.GetType().GetField("_enabled", flags)!.SetValue(history, false); // Test instance only; never change user settings/history.
            typeof(MainWindow).GetField("_aiManager", flags)!.SetValue(window, manager);
            typeof(MainWindow).GetField("_aiLaunchLifetime", flags)!.SetValue(window, new CancellationTokenSource());
            manager.Changed += changed;
            Pump(manager.DetectAsync("codex", "Windows", null, default));
            var menu = (MenuItem)window.FindName("LaunchAgentMenu");
            if (!menu.IsEnabled || menu.Items.Count != 1) throw new Exception("Cache updates must populate Launch Agent without restarting.");
            var beforeProcesses = AiActivity.Processes; var beforeReads = AiActivity.CacheReads;
            typeof(MainWindow).GetMethod("RebuildAgentLaunchMenu", flags)!.Invoke(window, null);
            if (AiActivity.Processes != beforeProcesses || AiActivity.CacheReads != beforeReads) throw new Exception("Menu rendering must use memory only.");
            using (var view = new AgentsView((_, _) => throw new Exception("Unexpected operation"), directory, manager))
            {
                var card = Descendants(view).OfType<AgentCardView>().First();
                foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
                {
                    AppTheme.Apply(theme);
                    card.Update(manager.MemorySnapshot.Single(), null, false, AgentOperation.Idle, ManualUpdateCheck.Ready, false);
                    var installed = Descendants(card).OfType<TextBlock>().Single(t => t.Text == "Installed");
                    var installedBrush = ((System.Windows.Media.SolidColorBrush)((Border)installed.Parent).Background).Color;
                    card.Update(new("codex", "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow), null, false, AgentOperation.Idle, ManualUpdateCheck.Ready, false);
                    var absent = Descendants(card).OfType<TextBlock>().Single(t => t.Text == "Not installed");
                    if (((System.Windows.Media.SolidColorBrush)((Border)absent.Parent).Background).Color == installedBrush)
                        throw new Exception("Installed/absent badge backgrounds must differ in both themes.");
                }
            }
            var create = typeof(MainWindow).GetMethod("CreateTerminalTabCore", flags)!;
            create.Invoke(window, [Enum.Parse(create.GetParameters()[0].ParameterType, "PowerShell"), directory, null, true]);
            var tabs = (System.Collections.IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
            var pane = tabs[0]!.GetType().GetProperty("ActivePane")!.GetValue(tabs[0])!;
            async Task Ready()
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                while (pane.GetType().GetProperty("Buffer")!.GetValue(pane) is not TerminalBuffer { ShellLaunchToken: not null }) await Task.Delay(25, timeout.Token);
            }
            Pump(Ready());
            pane.GetType().GetProperty("EnvironmentPathAtStart")!.SetValue(pane, TerminalCommandEnvironment.PathIdentity(TerminalCommandEnvironment.EffectivePath));
            var launch = typeof(MainWindow).GetMethod("LaunchAgentAsync", flags)!;
            var target = AgentLaunch.Targets(manager.MemorySnapshot).Single();
            Pump((Task)launch.Invoke(window, [target])!);
            if (tabs.Count != 1) throw new Exception("Pristine PowerShell pane should be reused after an atomic shell check.");
            Pump((Task)launch.Invoke(window, [target])!);
            if (tabs.Count != 2) throw new Exception("A previously launched pane must cause a new tab.");
            async Task WaitInvocations(int count)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!File.Exists(invocations) || File.ReadAllLines(invocations).Length < count) await Task.Delay(20, timeout.Token);
            }
            Pump(WaitInvocations(2));
            create.Invoke(window, [Enum.Parse(create.GetParameters()[0].ParameterType, "CommandPrompt"), directory, null, true]);
            var cmdPane = tabs[2]!.GetType().GetProperty("ActivePane")!.GetValue(tabs[2])!;
            async Task CmdReady()
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (cmdPane.GetType().GetProperty("Buffer")!.GetValue(cmdPane) is not TerminalBuffer b || !b.QuickInputMode.Ready) await Task.Delay(20, timeout.Token);
            }
            Pump(CmdReady());
            var cmdSession = (ConPtySession)cmdPane.GetType().GetProperty("Session")!.GetValue(cmdPane)!;
            cmdSession.Write("rem keep ");
            Pump((Task)launch.Invoke(window, [target])!); Pump(CmdReady());
            // REM must keep the launch command commented out. Clearing the input
            // would incorrectly execute the fixture and increment this file.
            if (tabs.Count != 3 || File.ReadAllLines(invocations).Length != 2)
                throw new Exception("CMD launch must append to existing input without clearing it or creating a tab.");
            Pump((Task)launch.Invoke(window, [target])!); Pump(WaitInvocations(3));
            if (tabs.Count != 3 || !ReferenceEquals(cmdPane.GetType().GetProperty("Session")!.GetValue(cmdPane), cmdSession))
                throw new Exception("Previously used CMD must launch in the same existing session.");
            Console.WriteLine("PASS live CMD launch appends pending text, submits Enter and reuses previously used sessions");
            Pump(manager.DetectAsync("codex", "Ubuntu", null, default));
            var agentMenu = (MenuItem)menu.Items[0];
            if (agentMenu.Items.Count != 2) throw new Exception("Windows and WSL installations must be selectable independently.");
            provider.Available = false;
            Pump(manager.DetectAsync("codex", "Windows", null, default)); Pump(manager.DetectAsync("codex", "Ubuntu", null, default));
            if (menu.IsEnabled || menu.Items.Count != 0) throw new Exception("Removal must immediately disable an empty launch menu.");
            Console.WriteLine("PASS live shared-cache menus, memory-only menu rendering, dual-theme status badges, integrated tab reuse/new-tab fallback and Windows/WSL grouping");
        }
        finally
        {
            manager.Changed -= changed;
            var allTabs = (System.Collections.IEnumerable)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
            var disposals = allTabs.Cast<object>().SelectMany(t => ((System.Collections.IEnumerable)t.GetType().GetProperty("Panes")!.GetValue(t)!).Cast<object>())
                .Select(p => (Task)p.GetType().GetMethod("DisposeAsync")!.Invoke(p, null)!).ToArray();
            Pump(Task.WhenAll(disposals));
            window.Close(); SynchronizationContext.SetSynchronizationContext(oldContext);
            for (var attempt = 0; ; attempt++)
            {
                try { Directory.Delete(directory, true); break; }
                catch (IOException) when (attempt < 40) { Pump(Task.Delay(50)); }
            }
        }
    }

    private static async Task CheckShellLaunchBridge(string scenario, string profile)
    {
        var token = Guid.NewGuid().ToString("N");
        var factory = typeof(MainWindow).GetMethod("GetProfileCommandWithLaunch", BindingFlags.NonPublic | BindingFlags.Static)!;
        var command = (string)factory.Invoke(null, [Enum.Parse(factory.GetParameters()[0].ParameterType, profile), false, null, null, token])!;
        var buffer = new TerminalBuffer(100, 30);
        var session = new ConPtySession(100, 30);
        var raw = new StringBuilder(); var readyCount = 0;
        session.Start(command, Path.GetTempPath());
        var reader = Task.Run(() =>
        {
            try
            {
                var decoder = Encoding.UTF8.GetDecoder(); var bytes = new byte[8192]; var chars = new char[8192]; int read;
                while ((read = session.Read(bytes)) > 0)
                {
                    var text = new string(chars, 0, decoder.GetChars(bytes, 0, read, chars, 0));
                    buffer.Process(text);
                    lock (raw)
                    {
                        raw.Append(text);
                        Volatile.Write(ref readyCount, System.Text.RegularExpressions.Regex.Matches(raw.ToString(), "RtlLaunchReady=" + token).Count);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
        });
        async Task WaitReady(int count)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try { while (Volatile.Read(ref readyCount) < count) await Task.Delay(25, timeout.Token); }
            catch (OperationCanceledException) { lock (raw) throw new Exception("Shell bridge not ready: " + raw); }
        }
        try
        {
            await WaitReady(1);
            if (buffer.ShellLaunchToken != token) throw new Exception("Shell readiness must match the exact pane token.");
            if (scenario == "erased") session.Write("hello\b\b\b\b\b");
            if (scenario == "dirty") session.Write("hello");
            if (scenario == "executed") { session.Write("Write-Output 'previous-user-command'; Clear-Host\r"); await WaitReady(2); }
            if (scenario == "executed" && buffer.ShellLaunchToken is not null) throw new Exception("A used shell must stop advertising eligibility even after Clear-Host.");
            var outcome = await ShellLaunchBridge.RequestAsync(token, buffer, session, "Write-Output 'LAUNCH-FIXTURE'", () => scenario != "raced", default);
            if (File.Exists(ShellLaunchBridge.RequestPath(token))) throw new Exception("Launch handoff files must be cleaned after completion/refusal.");
            if (outcome != (scenario is "pristine" or "erased" ? "accepted" : "refused"))
                lock (raw) throw new Exception("Atomic shell launch " + scenario + ": " + outcome + "\n" + raw);
            Console.WriteLine("PASS real PSReadLine atomic launch: " + profile + " / " + scenario);
        }
        finally { await Task.Run(session.Dispose); await reader.WaitAsync(TimeSpan.FromSeconds(10)); }
    }
}
