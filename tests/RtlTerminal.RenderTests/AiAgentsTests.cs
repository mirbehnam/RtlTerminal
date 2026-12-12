using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private static async Task ProbeAiDetection()
    {
        foreach (var definition in AgentCatalog.All)
        {
            var snapshot = await new LocalAgentProvider(definition).DetectAsync("Windows", null, default);
            Console.WriteLine(definition.Name + ": " + snapshot.State);
            foreach (var installation in snapshot.Installations)
                Console.WriteLine("  " + installation.Method + " | " + installation.Version + " | " + installation.Path);
            if (snapshot.Diagnostic is not null) Console.WriteLine(snapshot.Diagnostic);
        }
    }
    private static void CheckAiUi()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        if (AiActivity.Views + AiActivity.Detections + AiActivity.NetworkRequests + AiActivity.CacheReads + AiActivity.Processes != 0)
            throw new Exception("AI performed work before first use.");
        var menu = (Menu)window.FindName("MainMenu");
        var ai = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "AI"));
        if (ai.Items.Count != 4 || ai.Items[2] is not MenuItem { IsEnabled: false } || !Equals(((MenuItem)ai.Items[1]).Header, "Skill Library")) throw new Exception("AI must start with Agents, Skill Library, an uninitialized disabled Launch Agent menu, and AI Setup Doctor.");
        var open = typeof(MainWindow).GetMethod("AiAgents_Click", flags)!;
        open.Invoke(window, [window, new RoutedEventArgs()]);
        open.Invoke(window, [window, new RoutedEventArgs()]);
        var tabs = (IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
        if (tabs.Count != 1 || AiActivity.Views != 1 || AiActivity.Processes != 0 || AiActivity.CacheReads != 0)
            throw new Exception("AI tab is duplicated or started work before loading.");
        var tab = tabs[0]!;
        if (tab.GetType().GetProperty("BackgroundColor")!.GetValue(tab) is not System.Windows.Media.Color { R: 220, G: 15, B: 62 })
            throw new Exception("AI Agents must have its default red tab color.");
        var pane = tab.GetType().GetProperty("ActivePane")!.GetValue(tab)!;
        if (pane.GetType().GetProperty("Session")!.GetValue(pane) is not null)
            throw new Exception("The AI page started a terminal session.");
        var view = (AgentsView)tab.GetType().GetProperty("InternalContent")!.GetValue(tab)!;
        typeof(AgentsView).GetMethod("Draw", flags)!.Invoke(view, null);
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1050, 680)); root.Arrange(new Rect(0, 0, 1050, 680)); root.UpdateLayout();
        foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
        {
            AppTheme.Apply(theme);
            if (window.FindName("InternalTabContent") is not ContentControl { Visibility: Visibility.Visible })
                throw new Exception("The AI tab is not integrated into the main window.");
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(1050, 680, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            Directory.CreateDirectory("artifacts/ai-benchmarks");
            using var output = File.Create("artifacts/ai-benchmarks/ui-" + theme + ".png"); encoder.Save(output);
        }
        window.Close();
        Console.WriteLine("PASS AI startup zero-work counters, single integrated tab, no ConPTY page session, light/dark resources");
    }

    private static void CheckAiCommandHost()
    {
        var window = new MainWindow();
        var priorContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(window.Dispatcher));
        var run = typeof(MainWindow).GetMethod("RunTerminalCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        T Pump<T>(Task<T> task)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timeout.Tick += (_, _) => { timeout.Stop(); frame.Continue = false; };
            task.ContinueWith(_ => window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
            timeout.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); timeout.Stop();
            if (!task.IsCompleted) throw new Exception("Integrated command host timed out.");
            return task.GetAwaiter().GetResult();
        }
        try
        {
            foreach (var code in new[] { 0, 9 })
            {
                var plan = new CommandPlan(Guid.NewGuid(), AgentProcesses.PowerShell,
                    ["-NoProfile", "-Command", "Write-Output 'host-output'; exit " + code], Path.GetTempPath(), "Windows", "Host test", "test")
                { Verify = _ => Task.FromResult(true), VerifiedTitle = "Verified test", ResultDirectory = Path.GetFullPath("artifacts/ai-test-operations") };
                var result = Pump((Task<CommandResult>)run.Invoke(window, [plan, CancellationToken.None])!);
                if (result.ExitCode != code) throw new Exception("Integrated host returned the wrong exit code.");
            }
            var unverifiedPlan = new CommandPlan(Guid.NewGuid(), AgentProcesses.PowerShell, ["-NoProfile", "-Command", "exit 0"],
                Path.GetTempPath(), "Windows", "Verification failure", "test")
            { Verify = _ => Task.FromResult(false), ResultDirectory = Path.GetFullPath("artifacts/ai-test-operations") };
            var unverified = Pump((Task<CommandResult>)run.Invoke(window, [unverifiedPlan, CancellationToken.None])!);
            if (unverified.ExitCode != 0 || unverified.Verified != false) throw new Exception("Exit zero must not override failed verification.");
            var unverifiedTabs = (IList)typeof(MainWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var pendingTab = unverifiedTabs[unverifiedTabs.Count - 1]!;
            if (!((string)pendingTab.GetType().GetProperty("Title")!.GetValue(pendingTab)!).StartsWith("Verification pending:") ||
                pendingTab.GetType().GetProperty("CommandVerified")!.GetValue(pendingTab) is not null)
                throw new Exception("A successful command with inconclusive verification must not show Failed or a red failure icon.");
            var throwingVerifier = unverifiedPlan with { OperationId = Guid.NewGuid(), Verify = _ => throw new IOException("Probe unavailable") };
            var probeError = Pump((Task<CommandResult>)run.Invoke(window, [throwingVerifier, CancellationToken.None])!);
            if (probeError.ExitCode != 0 || probeError.Verified is not null || probeError.Error is null)
                throw new Exception("Verifier errors must preserve the actual successful installer exit code.");
            foreach (var code in new[] { 0, 2 })
            {
                var diagnostic = unverifiedPlan with { OperationId = Guid.NewGuid(), Arguments = ["-NoProfile", "-Command", "Write-Output 'diagnostic fixture'; exit " + code],
                    Verify = null, ExitTitle = exit => "Doctor fixture (exit " + exit + ")", ShowVerifiedIndicator = false };
                var result = Pump((Task<CommandResult>)run.Invoke(window, [diagnostic, CancellationToken.None])!);
                var diagnosticTabs = (IList)typeof(MainWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                var tab = diagnosticTabs[diagnosticTabs.Count - 1]!;
                if (result.ExitCode != code || !Equals(tab.GetType().GetProperty("CustomTitle")!.GetValue(tab), "Doctor fixture (exit " + code + ")") ||
                    tab.GetType().GetProperty("CommandVerified")!.GetValue(tab) is not null)
                    throw new Exception("Doctor tabs must retain the real exit code without a verified-installation checkmark.");
            }
            var commandTabs = (IList)typeof(MainWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var activeField = typeof(MainWindow).GetField("_activeTab", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var foreground = activeField.GetValue(window);
            var countBefore = commandTabs.Count;
            var backgroundPlan = new CommandPlan(Guid.NewGuid(), AgentProcesses.PowerShell,
                ["-NoProfile", "-Command", "Start-Sleep -Milliseconds 250; exit 0"], Path.GetTempPath(), "Windows", "Background installation", "test")
            { Verify = _ => Task.FromResult(true), StartInBackground = true, CloseOnVerifiedSuccess = true, ActivateOnFailure = true };
            using (var preCancelled = new CancellationTokenSource())
            {
                preCancelled.Cancel();
                if (!Pump((Task<CommandResult>)run.Invoke(window, [backgroundPlan, preCancelled.Token])!).Cancelled || commandTabs.Count != countBefore)
                    throw new Exception("Pre-cancelled installation created a tab or threw instead of returning cancellation.");
            }
            var background = (Task<CommandResult>)run.Invoke(window, [backgroundPlan, CancellationToken.None])!;
            SkillsPump(() => commandTabs.Count > countBefore);
            if (!ReferenceEquals(foreground, activeField.GetValue(window))) throw new Exception("Background installation stole tab selection.");
            if (Pump(background).Verified != true || commandTabs.Count != countBefore || !ReferenceEquals(foreground, activeField.GetValue(window)))
                throw new Exception("Verified background tab did not close or changed the selected tab.");
            foreach (var failedVerification in new[] { false, true })
            {
                var failedPlan = backgroundPlan with { OperationId = Guid.NewGuid(),
                    Arguments = ["-NoProfile", "-Command", "exit " + (failedVerification ? 0 : 7)], Verify = _ => Task.FromResult(false) };
                var result = Pump((Task<CommandResult>)run.Invoke(window, [failedPlan, CancellationToken.None])!);
                if (result.Verified != false || commandTabs.Count != ++countBefore || !ReferenceEquals(activeField.GetValue(window), commandTabs[countBefore - 1]))
                    throw new Exception("A failed/unverified background installation did not retain and select its output tab.");
            }
            using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
            var longPlan = new CommandPlan(Guid.NewGuid(), AgentProcesses.PowerShell,
                ["-NoProfile", "-Command", "Start-Sleep -Seconds 30"], Path.GetTempPath(), "Windows", "Cancel test", "test") { ResultDirectory = Path.GetFullPath("artifacts/ai-test-operations") };
            var cancelled = Pump((Task<CommandResult>)run.Invoke(window, [longPlan, stop.Token])!);
            if (!cancelled.Cancelled) throw new Exception("Integrated operation cancellation was lost.");
            var tabs = (IList)typeof(MainWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var priorPane = tabs[0]!.GetType().GetProperty("ActivePane")!.GetValue(tabs[0])!;
            var priorSession = (ConPtySession)priorPane.GetType().GetProperty("Session")!.GetValue(priorPane)!;
            if (!Pump(priorSession.WriteInputAsync("Write-Output 'unaffected-session'", true, default)).Success)
                throw new Exception("Cancelling one operation affected another terminal.");
            var interrupted = (Task<CommandResult>)run.Invoke(window, [longPlan with { OperationId = Guid.NewGuid() }, CancellationToken.None])!;
            window.Close();
            if (!Pump(interrupted).Cancelled) throw new Exception("Application shutdown failed to cancel an active command.");
            Console.WriteLine("PASS real command tabs, success/failure exit codes, verifier callback and cancellation");
        }
        finally { window.Close(); SynchronizationContext.SetSynchronizationContext(priorContext); }
    }

    private sealed class FakeAgentProvider(bool fail = false) : IAgentProvider
    {
        public AgentDefinition Definition => AgentCatalog.All[0];
        public Task<AgentSnapshot> DetectAsync(string environment, string? custom, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (fail) throw new UnauthorizedAccessException("injected");
            return Task.FromResult(new AgentSnapshot(Definition.Id, environment, AgentState.Installed,
                [new("C:\\example\\codex.exe", "1.2.3", "Unknown", true)], DateTimeOffset.UtcNow));
        }
    }
    private sealed class UpdateProvider(AgentDefinition definition) : IAgentProvider
    {
        public string Version = "1.0.0";
        public AgentDefinition Definition => definition;
        public Task<AgentSnapshot> DetectAsync(string environment, string? custom, CancellationToken ct) => Task.FromResult(
            new AgentSnapshot(definition.Id, environment, definition.Id == "codex" ? AgentState.Installed : AgentState.NotInstalled,
                definition.Id == "codex" ? [new("C:\\fixture\\codex.cmd", Version, "npm", true, DoctorSupported: true)] : [], DateTimeOffset.UtcNow));
    }
    private sealed class UpdateHttp : System.Net.Http.HttpMessageHandler
    {
        public int Calls;
        public bool Fail;
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (Fail) throw new System.Net.Http.HttpRequestException("Offline fixture");
            return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new System.Net.Http.StringContent("{\"name\":\"@openai/codex\",\"version\":\"2.0.0\"}") });
        }
    }
    private static void CheckAiAutoUpdates()
    {
        UiText.Select(UiLanguage.English, false);
        var directory = Path.GetFullPath("artifacts/ai-update-tests-" + Guid.NewGuid().ToString("N"));
        var providers = AgentCatalog.All.Select(d => new UpdateProvider(d)).ToArray();
        var http = new UpdateHttp();
        var manager = new AgentManager(directory, providers, () => new System.Net.Http.HttpClient(http, false));
        var view = new AgentsView((_, _) => throw new Exception("Opening the page must never install updates."), Path.GetTempPath(), manager);
        var window = new Window { Content = view, Width = 950, Height = 650 };
        var old = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(window.Dispatcher));
        try
        {
            window.Show();
            void PumpUpdate(Task task)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                task.ContinueWith(_ => window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
                timer.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); timer.Stop();
                if (!task.IsCompleted) throw new Exception("Automatic update check timed out."); task.GetAwaiter().GetResult();
            }
            void Refresh(bool force) => PumpUpdate((Task)typeof(AgentsView).GetMethod("RefreshAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(view, [force])!);
            Refresh(false);
            var banner = (TextBlock)typeof(AgentsView).GetField("updatesBanner", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(view)!;
            var update = Descendants(view).OfType<Button>().First(b => Equals(b.Content, "Update"));
            if (!update.IsEnabled || banner.Visibility != Visibility.Visible || !banner.Text.Contains("Update available") || http.Calls != 1)
                throw new Exception("Opening Agents must automatically detect updates, show a banner, and enable the supported Update action.");
            var check = Descendants(view).OfType<Button>().First(b => Equals(b.Content, "Check updates"));
            if (!ReferenceEquals(check.Parent, update.Parent) || Descendants(view).OfType<Button>().Any(b => Equals(b.Content, "Refresh installation") || Equals(b.Content, "Detect in WSL")))
                throw new Exception("Agent actions must share one row without the old refresh/WSL toolbar.");
            if (!Descendants(view).OfType<TextBlock>().Any(t => t.Text == "npm" && t.Parent is Border))
                throw new Exception("Installation method must be presented as a badge.");
            if (Descendants(view).OfType<Button>().Any(b => Equals(b.Content, "Launch"))) throw new Exception("Launch must be removed from Agents.");
            var codexCard = Descendants(view).OfType<AgentCardView>().First();
            var more = Descendants(codexCard).OfType<Button>().Single(b => Equals(b.Content, "More"));
            var doctorItem = more.ContextMenu!.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Doctor"));
            if (!doctorItem.IsEnabled || doctorItem.Visibility != Visibility.Visible) throw new Exception("Doctor must appear under More for a supported installed version.");
            var actionScroller = Descendants(codexCard).OfType<ScrollViewer>().First(s => s.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled);
            var outer = (ScrollViewer)view.Content;
            outer.ScrollToTop(); window.UpdateLayout();
            var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 1, -120)
                { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
            actionScroller.RaiseEvent(wheel); window.UpdateLayout();
            if (!wheel.Handled || outer.VerticalOffset <= 0) throw new Exception("Wheel scrolling over card actions must scroll the page.");
            var absentCard = Descendants(view).OfType<AgentCardView>().First(c => Descendants(c).OfType<TextBlock>().Any(t => t.Text == "MiMo Code"));
            var absentMore = Descendants(absentCard).OfType<Button>().Single(b => Equals(b.Content, "More"));
            if (absentMore.ContextMenu!.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Doctor")).Visibility != Visibility.Collapsed)
                throw new Exception("Doctor must be hidden for unsupported or absent agents.");
            if (Descendants(absentCard).OfType<Button>().Any(b => b.Content is string label && label is "Launch" or "Update" or "Check updates" or "More" && b.Visibility != Visibility.Collapsed) ||
                !Descendants(absentCard).OfType<Button>().Any(b => Equals(b.Content, "Install") && b.Visibility == Visibility.Visible))
                throw new Exception("Absent agents must show Install and hide installed-only actions.");
            var details = Descendants(view).OfType<Expander>().First(); details.IsExpanded = true;
            PumpUpdate((Task)typeof(AgentsView).GetMethod("CheckUpdatesAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(view, [AgentCatalog.All[0], "Windows", CancellationToken.None, true])!);
            typeof(AgentsView).GetMethod("Draw", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(view, null);
            if (check.IsEnabled || !Equals(check.Content, "Checked") || !details.IsExpanded || http.Calls != 2)
                throw new Exception("Manual check state or stable card details were lost.");
            providers.Single(p => p.Definition.Id == "codex").Version = "2.0.0";
            Refresh(true);
            update = Descendants(view).OfType<Button>().First(b => Equals(b.Content, "Update"));
            if (update.IsEnabled || banner.Visibility != Visibility.Collapsed || http.Calls != 2 || !check.IsEnabled)
                throw new Exception("An up-to-date agent must disable Update and reuse cached metadata.");
            http.Fail = true;
            PumpUpdate((Task)typeof(AgentsView).GetMethod("CheckUpdatesAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(view, [AgentCatalog.All[0], "Windows", CancellationToken.None, true])!);
            if (!check.IsEnabled || !Equals(check.Content, UiText.Get("Retry"))) throw new Exception("A failed manual update check must remain retryable.");
            Console.WriteLine("PASS automatic page-entry update check, update banner/button, no automatic installation, metadata cache and up-to-date reset");
        }
        finally { view.Dispose(); window.Close(); http.Dispose(); SynchronizationContext.SetSynchronizationContext(old); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    private static async Task CheckAiCore()
    {
        var agy = AgentCatalog.All.Single(d => d.Id == "antigravity");
        var installer = AgentManager.Plan(agy, new(agy.Id, "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow), null, AgentAction.Install, Path.GetTempPath());
        if (!installer.Command.Contains("https://antigravity.google/cli/install.ps1") || installer.Command.Contains("Bypass"))
            throw new Exception("Antigravity installation must use the official disclosed source without bypassing Windows security policy.");
        if (agy.Command != "agy" || AgentCatalog.All.Any(d => d.Id == "gemini")) throw new Exception("The catalog must use Antigravity instead of legacy Gemini CLI.");
        var changelog = "# Changelog\n## Antigravity App\n### [v9.9.9](/releases?tab=hub&version=9.9.9)\n## Antigravity CLI\n\n### [v1.5.24](/releases?tab=cli&version=1.5.24)\nLatest\n## IDE extensions\n### [v8.8.8](ignored)\n";
        if (AgentUpdates.ParseMetadata(agy, Encoding.UTF8.GetBytes(changelog)) != "1.5.24" ||
            AgentUpdates.ParseMetadata(agy, Encoding.UTF8.GetBytes("## Antigravity App\n### [v9.9.9](app)")) is not null)
            throw new Exception("Antigravity metadata confused CLI and App versions.");
        var installedAgent = new AgentInstallation("agent.exe", "1.5.23", "Native", true);
        var available = new AgentSnapshot(agy.Id, "Windows", AgentState.Installed, [installedAgent], DateTimeOffset.UtcNow, LatestVersion: "1.5.24");
        if (!AgentUpdates.Available(available) || !AgentUpdates.Supports(agy, available, installedAgent, AgentAction.Update) ||
            AgentUpdates.Supports(agy, available with { LatestVersion = "1.5.23" }, installedAgent, AgentAction.Update) ||
            AgentUpdates.Supports(agy, available, installedAgent with { Method = "Unknown" }, AgentAction.Update) ||
            AgentUpdates.Supports(agy, available, installedAgent, AgentAction.Uninstall))
            throw new Exception("Update availability and safe operation enablement are incorrect.");
        if (AgentUpdates.Compare("1.10.0", "1.9.0") is not > 0 || AgentUpdates.Compare("1.0.0-beta.2", "1.0.0-beta.11") is not < 0 ||
            AgentUpdates.Compare("1.0.0", "1.0.0-beta") is not > 0 || AgentUpdates.Compare("unknown", "1.0.0") is not null)
            throw new Exception("Version comparison is unsafe.");
        var claude = AgentCatalog.All.Single(d => d.Id == "claude");
        var wingetInstall = installedAgent with { Method = "WinGet" };
        if (!AgentUpdates.Supports(claude, available with { LatestSource = "WinGet" }, wingetInstall, AgentAction.Update) ||
            AgentUpdates.Supports(claude, available with { LatestSource = "npm" }, wingetInstall, AgentAction.Update))
            throw new Exception("WinGet updates must use the WinGet release channel.");
        var mimo = AgentCatalog.All.Single(d => d.Id == "mimo");
        if (!AgentUpdates.Supports(mimo, available, installedAgent with { UpdateSupported = true }, AgentAction.Update) ||
            AgentUpdates.Supports(mimo, available, installedAgent, AgentAction.Update)) throw new Exception("MiMo update capability must be verified.");
        var longPath = "C:/" + new string('a', 100) + "/agent.exe";
        if (!AgentCardView.CompactPath(longPath).EndsWith("agent.exe") || AgentCardView.CompactPath(longPath).Length >= longPath.Length)
            throw new Exception("Compact paths must preserve the executable name.");
        var directory = Path.Combine(Path.GetTempPath(), "rtl-ai-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "agents-v4.json"), "{broken-json");
            using (var manager = new AgentManager(directory, [new FakeAgentProvider()]))
            {
                if ((await manager.CachedAsync("Windows", default)).Length != 0) throw new Exception("Corrupt cache was accepted.");
                var result = await manager.DetectAsync("codex", "Windows", null, default);
                if (result.State != AgentState.Installed) throw new Exception("Detection failed.");
                if (!manager.TryBegin("codex", "Windows") || manager.TryBegin("codex", "Windows")) throw new Exception("Overlapping operations were allowed.");
                manager.End("codex", "Windows");
            }
            using (var manager = new AgentManager(directory, [new FakeAgentProvider()]))
                if ((await manager.CachedAsync("Windows", default)).Single().Installations[0].Method != "Unknown") throw new Exception("Persistent cache did not round-trip.");
            using (var manager = new AgentManager(directory, [new FakeAgentProvider(true)]))
            {
                var failed = await manager.DetectAsync("codex", "Windows", null, default);
                if (failed.State != AgentState.Unknown || failed.Diagnostic is null) throw new Exception("Provider failure was reported as Not Installed.");
                using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
                try { await manager.DetectAsync("codex", "Windows", null, cancelled.Token); throw new Exception("Cancellation ignored."); }
                catch (OperationCanceledException) { }
            }
            var snapshot = new AgentSnapshot("codex", "Windows", AgentState.Installed, [new("missing.exe", "1.0.0", "Unknown", true)], DateTimeOffset.UtcNow);
            foreach (var action in new[] { AgentAction.Update, AgentAction.Uninstall, AgentAction.Reinstall })
            {
                try { AgentManager.Plan(AgentCatalog.All[0], snapshot, snapshot.Installations[0], action, directory); throw new Exception("Unknown-method mutation allowed."); }
                catch (NotSupportedException) { }
            }
            try { AgentManager.Plan(AgentCatalog.All[0], snapshot, snapshot.Installations[0] with { DoctorSupported = true }, AgentAction.Doctor, directory); throw new Exception("Missing doctor path accepted."); }
            catch (IOException) { }
            if (CommandPlan.Quote("x'; Write-Output bad; '") != "'x''; Write-Output bad; '''") throw new Exception("PowerShell quoting failed.");
            var gravity = AgentCatalog.All.Single(d => d.Id == "antigravity");
            var gravityInstall = new AgentInstallation("unused.exe", "1.5.26", "Native", true);
            var gravitySnapshot = new AgentSnapshot(gravity.Id, "Windows", AgentState.Installed, [gravityInstall], DateTimeOffset.UtcNow, LatestVersion: "1.5.16");
            if (AgentUpdates.Available(gravitySnapshot, gravityInstall) || AgentCardView.VersionText(gravitySnapshot, gravityInstall).Contains("1.5.16"))
                throw new Exception("An older remote release must not be displayed as an upgrade.");
            foreach (var definition in AgentCatalog.All)
            {
                var absent = new AgentSnapshot(definition.Id, "Ubuntu", AgentState.NotInstalled, [], DateTimeOffset.UtcNow);
                var supported = AgentWslInstall.Package(definition.Id) is not null;
                if (AgentUpdates.Supports(definition, absent, null, AgentAction.Install) != supported || AgentUpdates.Supports(definition, absent, null, AgentAction.Update))
                    throw new Exception("WSL installation capabilities are incorrect.");
                if (!supported) continue;
                var installPlan = AgentManager.Plan(definition, absent, null, AgentAction.Install, directory);
                if (!installPlan.Arguments.Take(4).SequenceEqual(new[] { "--distribution", "Ubuntu", "--cd", "~" }) ||
                    !installPlan.Arguments.Last().Contains(AgentWslInstall.Package(definition.Id) + "@latest") || installPlan.Arguments.Last().Contains("sudo"))
                    throw new Exception("WSL installation must run the allowlisted package in the selected distribution without sudo.");
            }
            var removeFile = Path.Combine(directory, "agent's & executable.exe");
            var keepFile = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(removeFile, "first"); await File.WriteAllTextAsync(keepFile, "preserved");
            var removalScript = AgentRemoval.Script(removeFile);
            await File.WriteAllTextAsync(removeFile, "changed");
            var refused = await AgentProcesses.RunAsync(AgentProcesses.PowerShell, ["-NoProfile", "-Command", removalScript], default);
            if (refused.Code == 0 || !File.Exists(removeFile)) throw new Exception("Changed removal target must be refused.");
            var removed = await AgentProcesses.RunAsync(AgentProcesses.PowerShell, ["-NoProfile", "-Command", AgentRemoval.Script(removeFile)], default);
            if (removed.Code != 0 || File.Exists(removeFile) || await File.ReadAllTextAsync(keepFile) != "preserved")
                throw new Exception("Native removal must delete only the selected file and preserve unrelated configuration. " + removed.Code + ": " + removed.Text);
            var otherInstallation = new AgentInstallation("other.exe", "1.0.0", "npm", true);
            if (!AgentRemoval.Verified(new(removeFile, "1.0.0", "Native", true), snapshot with { Installations = [otherInstallation] }) ||
                AgentRemoval.Verified(new(keepFile, "1.0.0", "Native", true), snapshot with { Installations = [] }))
                throw new Exception("Removal verification must distinguish selected and remaining installations.");
            Console.WriteLine("PASS native removal identity guard, file preservation, selected-installation verification, WSL installation plans and downgrade display regression");
            var native = Path.Combine(directory, "custom's & agent"); Directory.CreateDirectory(native);
            var manual = Path.Combine(native, "codex.cmd");
            await File.WriteAllTextAsync(manual, "@echo off\r\nif \"%~1\"==\"--help\" (\r\necho Commands:\r\necho   doctor  Diagnose installation\r\nexit /b 0\r\n)\r\necho 1.2.3\r\nexit /b 0\r\n");
            var npm = Path.Combine(directory, "npm"); Directory.CreateDirectory(npm);
            var shim = Path.Combine(npm, "codex.cmd");
            await File.WriteAllTextAsync(shim, "@echo off\r\nrem node_modules/@openai/codex/bin/codex.js\r\necho 2.3.4\r\nexit /b 0\r\n");
            var manifestDirectory = Path.Combine(npm, "node_modules", "@openai", "codex"); Directory.CreateDirectory(manifestDirectory);
            await File.WriteAllTextAsync(Path.Combine(manifestDirectory, "package.json"), "{\"name\":\"@openai/codex\"}");
            var js = Path.Combine(manifestDirectory, "bin", "codex.js"); Directory.CreateDirectory(Path.GetDirectoryName(js)!);
            await File.WriteAllTextAsync(js, "console.log('codex-cli 2.3.4');");
            await File.WriteAllTextAsync(Path.Combine(manifestDirectory, "package.json"), "{\"name\":\"@openai/codex\",\"bin\":{\"codex\":\"bin/codex.js\"}}");
            if (AgentProcesses.Find("node").Any(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                var direct = NpmShimCommand.Resolve(shim);
                if (direct is null || direct.Value.Entry != js) throw new Exception("Verified npm Codex shim must resolve to its real Node entry point.");
                var versionResult = await AgentProcesses.RunAsync(shim, ["--version"], default);
                if (versionResult.Code != 0 || !versionResult.Text.Contains("codex-cli 2.3.4")) throw new Exception("npm Codex verification must work through Node without a secondary PowerShell process.");
            }
            var detected = await new LocalAgentProvider(AgentCatalog.All[0], [manual, shim]).DetectAsync("Windows", null, default);
            if (detected.State != AgentState.Installed || detected.Installations.Length != 2 ||
                !detected.Installations.Any(i => i.Method == "Unknown" && i.Version == "1.2.3") ||
                !detected.Installations.Any(i => i.Method == "npm" && i.Version == "2.3.4"))
                throw new Exception("Multiple executable versions or npm shim provenance detection failed.");
            var doctorInstallation = detected.Installations.Single(i => i.Path == manual);
            if (!doctorInstallation.DoctorSupported || detected.Installations.Single(i => i.Path == shim).DoctorSupported ||
                AgentDoctor.Advertised("Usage: tool [prompt]\nPlease run doctor to diagnose") || !AgentDoctor.Advertised("Commands:\n  doctor [options]  Diagnose"))
                throw new Exception("Doctor must be confirmed in the installed version's command list.");
            var doctorPlan = AgentManager.Plan(AgentCatalog.All[0], detected, doctorInstallation, AgentAction.Doctor, "missing-working-directory");
            if (doctorPlan.Executable != manual || !doctorPlan.Arguments.SequenceEqual(new[] { "doctor" }) || doctorPlan.Verify is not null || doctorPlan.ShowVerifiedIndicator ||
                doctorPlan.WorkingDirectory != Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) || doctorPlan.ExitTitle?.Invoke(2) != "Doctor: OpenAI Codex CLI (exit 2)")
                throw new Exception("Doctor must use the selected executable, home and an independent diagnostic result.");
            var linuxDoctor = doctorInstallation with { Path = "/home/user/a path/codex", Method = "Unknown" };
            var wslDoctor = AgentManager.Plan(AgentCatalog.All[0], detected with { Environment = "Ubuntu" }, linuxDoctor, AgentAction.Doctor, directory);
            if (!wslDoctor.Arguments.SequenceEqual(new[] { "--distribution", "Ubuntu", "--cd", "~", "--exec", linuxDoctor.Path, "doctor" }))
                throw new Exception("Doctor must target exactly the selected WSL distribution and executable.");
            if (AgentDoctor.Supports(AgentCatalog.All.Single(d => d.Id == "mimo"), doctorInstallation) ||
                AgentDoctor.Supports(AgentCatalog.All[0], doctorInstallation with { Runnable = false }) ||
                AgentDoctor.ResultText(new(0, false)).Contains("verified", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Diagnostic capability/result must not imply installation or health verification.");
            Console.WriteLine("PASS Doctor help capability detection, unsupported versions, selected Windows/WSL plans and independent diagnostic reporting");
            var opencode = AgentCatalog.All.Single(d => d.Id == "opencode");
            var openShim = Path.Combine(npm, "opencode.cmd");
            await File.WriteAllTextAsync(openShim, "@echo off\r\nrem node_modules/@opencode/cli/bin/opencode.exe\r\nexit /b 0\r\n");
            var openPackage = Path.Combine(npm, "node_modules", "@opencode", "cli"); Directory.CreateDirectory(openPackage);
            await File.WriteAllTextAsync(Path.Combine(openPackage, "package.json"), "{\"name\":\"@opencode/cli\",\"version\":\"2.4.5\"}");
            var openResult = await new LocalAgentProvider(opencode, [openShim]).DetectAsync("Windows", null, default);
            var openInstall = openResult.Installations.Single();
            if (openInstall.Method != "npm" || openInstall.PackageId != "@opencode/cli" || openInstall.Version != "2.4.5" || !openInstall.VersionFromPackage)
                throw new Exception("OpenCode package identity/version fallback was not verified.");
            if (!AgentUpdates.Supports(opencode, openResult with { LatestVersion = "2.5.0" }, openInstall, AgentAction.Update) ||
                AgentUpdates.Supports(opencode, openResult with { LatestVersion = "2.5.0" }, openInstall with { PackageId = "untrusted" }, AgentAction.Update))
                throw new Exception("OpenCode updates must target only the verified allowlisted npm package.");
            using (var offline = new AgentManager(directory, [new FakeAgentProvider()], () => new System.Net.Http.HttpClient(new FailedHttp())))
                if (await offline.LatestAsync(AgentCatalog.All[0], default) is not null) throw new Exception("Offline metadata must not invent a version.");
            using (var invalid = new AgentManager(directory, [new FakeAgentProvider()], () => new System.Net.Http.HttpClient(new FailedHttp(false))))
                if (await invalid.LatestAsync(AgentCatalog.All[0], default) is not null) throw new Exception("Malformed metadata must not invent a version.");
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(100)))
            {
                try { await AgentProcesses.RunAsync(AgentProcesses.PowerShell, ["-NoProfile", "-Command", "Start-Sleep 30"], timeout.Token); throw new Exception("Probe ignored cancellation."); }
                catch (OperationCanceledException) { }
            }
            await CheckAiCommand(0); await CheckAiCommand(7);
            Console.WriteLine("PASS AI corrupt/atomic cache, unknown installation, provider failure, cancellation, operation conflict, safe plan validation and real ConPTY exit codes");
        }
        finally { Directory.Delete(directory, true); }
    }
    private sealed class FailedHttp(bool offline = true) : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken ct) =>
            offline ? throw new System.Net.Http.HttpRequestException("offline fixture") :
            Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("{not-json") });
    }
    private static async Task CheckAiCommand(int code)
    {
        var plan = new CommandPlan(Guid.NewGuid(), AgentProcesses.PowerShell,
            ["-NoProfile", "-Command", "Write-Output 'AI-live-output'; exit " + code], Path.GetTempPath(), "Windows", "AI test", "test") { ResultDirectory = Path.GetFullPath("artifacts/ai-test-operations") };
        using var script = new TerminalCommandScript(plan);
        var session = new ConPtySession(80, 24);
        var text = new StringBuilder();
        session.Start(script.CommandLine, Path.GetTempPath());
        var reader = Task.Run(() =>
        {
            try { var buffer = new byte[8192]; int read; while ((read = session.Read(buffer)) > 0) lock (text) text.Append(Encoding.UTF8.GetString(buffer, 0, read)); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
        });
        try
        {
            var actual = await script.Completion.WaitAsync(TimeSpan.FromSeconds(20));
            if (actual != code) throw new Exception("Child exit code was confused with the persistent shell exit code.");
            // Verify that a successful/failed command leaves an interactive shell alive.
            var input = await session.WriteInputAsync("Write-Output 'AI-shell-remains'", true, default);
            if (!input.Success) throw new Exception("The terminal stopped accepting input after command completion.");
        }
        finally { await Task.Run(session.Dispose); await reader.WaitAsync(TimeSpan.FromSeconds(10)); }
        lock (text) if (!text.ToString().Contains("AI-live-output")) throw new Exception("ConPTY did not carry live command output.");
    }
}
