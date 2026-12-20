using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Windows;
using System.Windows.Controls;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private sealed class DoctorStubAgentProvider(AgentDefinition def, AgentSnapshot snapshot) : IAgentProvider
    {
        public AgentDefinition Definition => def;
        public Task<AgentSnapshot> DetectAsync(string environment, string? custom, CancellationToken ct) =>
            Task.FromResult(snapshot with { Environment = environment });
    }

    private sealed class ThrowingDiagnosticCheck : IDiagnosticCheck
    {
        public string Id => "fault-injection";
        public DiagnosticCategory Category => DiagnosticCategory.SystemEnvironment;
        public string Title => "Fault Injection Check";
        public bool DeepOnly => false;
        public bool SupportsEnvironment(string environment) => true;
        public Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct) =>
            throw new InvalidOperationException("Simulated check failure sk-proj-secret1234567890");
    }

    private sealed class SlowDiagnosticCheck : IDiagnosticCheck
    {
        public string Id => "slow-check";
        public DiagnosticCategory Category => DiagnosticCategory.Dependencies;
        public string Title => "Slow Check";
        public bool DeepOnly => false;
        public bool SupportsEnvironment(string environment) => true;
        public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
        {
            await Task.Delay(5000, ct);
            return [new("slow.ok", Id, Category, context.Environment, DiagnosticStatus.Passed, Title, "Done", CheckedAt: DateTimeOffset.UtcNow)];
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private static void CheckDoctorUi()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiText.Select(UiLanguage.English, persist: false);
        AppTheme.Apply(AppThemeKind.Dark);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        AiActivity.Views = AiActivity.Detections = AiActivity.CacheReads = AiActivity.NetworkRequests = AiActivity.Processes = AiActivity.DoctorScans = 0;

        var requested = 0;
        bool FakeLaunch(System.Diagnostics.ProcessStartInfo start)
        {
            requested++;
            if (!start.UseShellExecute || start.Verb != "runas" || !start.ArgumentList.Contains(DoctorAccess.Argument))
                throw new Exception("Doctor must request UAC and pass only its dedicated entry argument.");
            return true;
        }
        if (DoctorAccess.Request(true, FakeLaunch) != DoctorAccessResult.Allowed || requested != 0 ||
            DoctorAccess.Request(false, FakeLaunch) != DoctorAccessResult.Relaunched || requested != 1)
            throw new Exception("Doctor access must require elevation before opening locally.");
        if (DoctorAccess.Request(false, _ => throw new System.ComponentModel.Win32Exception(1223)) != DoctorAccessResult.Cancelled ||
            DoctorAccess.Request(false, _ => false) != DoctorAccessResult.Failed)
            throw new Exception("Declined or failed UAC must never permit Doctor access.");
        var window = new MainWindow();
        if (AiActivity.Views + AiActivity.Detections + AiActivity.NetworkRequests + AiActivity.CacheReads + AiActivity.Processes + AiActivity.DoctorScans != 0)
            throw new Exception("AI Setup Doctor performed work during MainWindow startup.");

        var menu = (Menu)window.FindName("MainMenu");
        var ai = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "AI"));
        if (ai.Items.Count != 4 || !Equals(((MenuItem)ai.Items[3]).Header, "AI Setup Doctor"))
            throw new Exception("AI Setup Doctor menu item is missing or out of order.");

        var openDoctor = typeof(MainWindow).GetMethod("OpenDoctorCore", flags)!;
        openDoctor.Invoke(window, null);
        openDoctor.Invoke(window, null);

        var tabs = (IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
        if (tabs.Count != 1) throw new Exception("AI Setup Doctor must open as a singleton internal tab.");

        var tab = tabs[0]!;
        var pane = tab.GetType().GetProperty("ActivePane")!.GetValue(tab)!;
        if (pane.GetType().GetProperty("Session")!.GetValue(pane) is not null)
            throw new Exception("AI Setup Doctor tab must not start a terminal shell.");

        var view = (DoctorView)tab.GetType().GetProperty("InternalContent")!.GetValue(tab)!;
        var sampleSnap = new DiagnosticReportSnapshot(
            "Windows",
            DiagnosticScanMode.Quick,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            false,
            [
                new("suggested.ffmpeg", "suggested-tools", DiagnosticCategory.SuggestedTools, "Windows", DiagnosticStatus.Optional, "FFmpeg", "Optional audio/video tool", CheckedAt: DateTimeOffset.UtcNow),
                new("suggested.imagemagick", "suggested-tools", DiagnosticCategory.SuggestedTools, "Windows", DiagnosticStatus.Optional, "ImageMagick", "Optional image processing", CheckedAt: DateTimeOffset.UtcNow),
                new("pkg.npm", "package-managers", DiagnosticCategory.PackageManagers, "Windows", DiagnosticStatus.Failed, "npm", "Missing", CheckedAt: DateTimeOffset.UtcNow,
                    Remediations: [new("install-npm-node-lts", DiagnosticRemediationKind.Command, "Install npm", "Install npm", "Windows", "Install Node.js LTS and npm",
                        BuildPlan: (wd, _, _) => Task.FromResult(DoctorNpmInstaller.Plan(null, wd)))]),
                new("tools.git", "development-tools", DiagnosticCategory.DevelopmentTools, "Windows", DiagnosticStatus.Warning, "Git", "Missing", CheckedAt: DateTimeOffset.UtcNow,
                    Remediations: [new("install-git-winget", DiagnosticRemediationKind.Command, "Install Git", "Install Git", "Windows", "Install Git for Windows",
                        BuildPlan: (wd, _, _) => Task.FromResult(DoctorGitInstaller.Plan(null, wd)))]),
                new("shell.cmd", "shell-environment", DiagnosticCategory.ShellEnvironment, "Windows", DiagnosticStatus.Passed, "Command Prompt", "Available", CheckedAt: DateTimeOffset.UtcNow),
                new("shell.powershell", "shell-environment", DiagnosticCategory.ShellEnvironment, "Windows", DiagnosticStatus.Passed, "Windows PowerShell", "Available", CheckedAt: DateTimeOffset.UtcNow),
                new("shell.pwsh", "shell-environment", DiagnosticCategory.ShellEnvironment, "Windows", DiagnosticStatus.Optional, "PowerShell 7", "Not installed", CheckedAt: DateTimeOffset.UtcNow),
                new("shell.gitbash", "shell-environment", DiagnosticCategory.ShellEnvironment, "Windows", DiagnosticStatus.Optional, "Git Bash", "Not installed", CheckedAt: DateTimeOffset.UtcNow),
                new("sys.ok", "system-environment", DiagnosticCategory.SystemEnvironment, "Windows", DiagnosticStatus.Passed, "Windows OS", "Windows 11 ready.", CheckedAt: DateTimeOffset.UtcNow),
                new("path.warn", "path-environment", DiagnosticCategory.PathEnvironment, "Windows", DiagnosticStatus.Warning, "Process PATH Out of Sync", "1 entry pending.", Impact: "New shells see updated PATH.", CheckedAt: DateTimeOffset.UtcNow),
                new("dep.fail", "dependencies", DiagnosticCategory.Dependencies, "Windows", DiagnosticStatus.Failed, "Node.js", "Required by Codex CLI.", AffectedComponent: "Codex CLI", Importance: DependencyImportance.Required, CheckedAt: DateTimeOffset.UtcNow)
            ]);
        typeof(DoctorView).GetField("snapshot", flags)!.SetValue(view, sampleSnap);
        view.RenderResults();

        var metrics = Descendants(view).OfType<Border>().Where(b => b.Tag is string tag && tag.StartsWith("DoctorMetric:")).ToArray();
        if (metrics.Length != 4 || metrics.Any(m => m.MinHeight > 76) ||
            !metrics.Select(m => (string)m.Tag).SequenceEqual(new[] { "DoctorMetric:Passed", "DoctorMetric:Warnings", "DoctorMetric:Issues", "DoctorMetric:Suggested" }))
            throw new Exception("Doctor summary must contain four compact Passed/Warnings/Issues/Suggested cards, without Last Scan.");
        foreach (var (tag, count) in new[] { ("Passed", "3"), ("Warnings", "2"), ("Issues", "2"), ("Suggested", RtlTerminal.Tools.ToolRegistry.Suggested.Count().ToString()) })
            if (!Descendants(metrics.Single(m => Equals(m.Tag, "DoctorMetric:" + tag))).OfType<TextBlock>().Any(t => t.Text == count))
                throw new Exception("Metric count must use its actual diagnostic status: " + tag);
        var resultHost = (StackPanel)typeof(DoctorView).GetField("resultsHost", flags)!.GetValue(view)!;
        var promoted = resultHost.Children.OfType<Border>().Take(2).ToArray();
        if (promoted.Length != 2 || !Descendants(promoted[0]).OfType<TextBlock>().Any(t => t.Text == "npm") ||
            !Descendants(promoted[1]).OfType<TextBlock>().Any(t => t.Text == "Git"))
            throw new Exception("Missing npm and Git must be promoted first in that order, ahead of unrelated categories.");
        var shellGroup = Descendants(view).OfType<Border>().Single(b => Equals(b.Tag, "DoctorShellGroup"));
        if (((StackPanel)shellGroup.Child).Children.Count != 4)
            throw new Exception("Shell diagnostics must share one compact four-row card.");
        foreach (var id in new[] { "shell.pwsh", "shell.gitbash", "path.warn", "dep.fail" })
            if (!Descendants(view).OfType<Button>().Any(b => Equals(b.Tag, id)))
                throw new Exception("Each reported problem must expose a repair/options button: " + id);
        if (Descendants(view).OfType<Button>().Any(b => Equals(b.Tag, "shell.cmd")))
            throw new Exception("Healthy shells must not expose repair actions.");
        var repairPlan = new CommandPlan(Guid.NewGuid(), @"C:\Windows\System32\sfc.exe", ["/scannow"], @"C:\", "Windows", "System repair", "SFC");
        if (!ReferenceEquals(repairPlan, DoctorRepairCommands.ForExecution(repairPlan, true, true)) ||
            !ReferenceEquals(repairPlan, DoctorRepairCommands.ForExecution(repairPlan, false, false)))
            throw new Exception("Repairs must not elevate unnecessarily.");
        var elevatedPlan = DoctorRepairCommands.ForExecution(repairPlan, true, false);
        var elevatedScript = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(elevatedPlan.Arguments[^1]));
        if (!elevatedScript.Contains("-Verb RunAs") || !elevatedScript.Contains("-Wait -PassThru") || !elevatedScript.Contains("exit 1223"))
            throw new Exception("Administrator repairs must request UAC, await completion and report cancellation/failure.");
        try { DoctorRepairCommands.ForExecution(repairPlan with { Environment = "Ubuntu" }, true, false); throw new Exception("UAC must not be used for Linux repairs."); }
        catch (NotSupportedException) { }
        foreach (var id in new[] { "pkg.npm", "tools.git" })
        {
            var actionButton = Descendants(view).OfType<Button>().Single(b => Equals(b.Tag, id));
            if (actionButton.MinHeight < 44 || actionButton.MinWidth < 180)
                throw new Exception("npm and Git installation actions must be prominent, not tiny inline buttons.");
        }
        foreach (var npm in new[] { true, false })
        {
            var sawQuickInstall = false;
            var quickWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            quickWatch.Tick += (_, _) =>
            {
                var dialog = Application.Current!.Windows.OfType<Window>().FirstOrDefault(w => w.Title == (npm ? "Install npm" : "Install Git"));
                if (dialog is null) return;
                quickWatch.Stop();
                var actions = Descendants(dialog).OfType<Button>().Where(b => Equals(b.Content, "Download and install")).ToArray();
                sawQuickInstall = actions.Length == 1 && actions[0].MinHeight >= 44 && !Descendants(dialog).OfType<TextBox>().Any();
                dialog.Close();
            };
            quickWatch.Start();
            typeof(DoctorView).GetMethod("ConfirmQuickInstall", flags)!.Invoke(view, [npm]);
            quickWatch.Stop();
            if (!sawQuickInstall) throw new Exception("npm/Git confirmation must be concise with one prominent download/install action, without command text.");
        }
        var optionsOpened = false;
        var modalWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        modalWatch.Tick += (_, _) =>
        {
            var dialog = Application.Current!.Windows.OfType<Window>().FirstOrDefault(w => w.Title == "Fix options");
            if (dialog is null) return;
            optionsOpened = true; modalWatch.Stop(); dialog.Close();
        };
        modalWatch.Start();
        Descendants(view).OfType<Button>().Single(b => Equals(b.Tag, "path.warn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        modalWatch.Stop();
        if (!optionsOpened) throw new Exception("Fix options must open visible actionable UI even when Details is already expanded.");
        window.Measure(new Size(1100, 720)); window.Arrange(new Rect(0, 0, 1100, 720)); window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1100, 720));
        root.Arrange(new Rect(0, 0, 1100, 720));
        root.UpdateLayout();

        foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
        {
            AppTheme.Apply(theme);
            root.InvalidateVisual();
            root.Measure(new Size(1100, 720));
            root.Arrange(new Rect(0, 0, 1100, 720));
            root.UpdateLayout();
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(1100, 720, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            Directory.CreateDirectory("artifacts/ai-benchmarks");
            using var output = File.Create("artifacts/ai-benchmarks/doctor-" + theme + ".png");
            encoder.Save(output);
        }

        // A very long technical path must not push the window caption or tabs offscreen.
        typeof(DoctorView).GetField("snapshot", flags)!.SetValue(view, sampleSnap with {
            Results = [new("path.long", "path-environment", DiagnosticCategory.PathEnvironment, "Windows", DiagnosticStatus.Optional,
                "Paths", "Copy paths individually", Details: @"C:\" + new string('x', 1600), CheckedAt: DateTimeOffset.UtcNow)] });
        view.RenderResults();
        foreach (var width in new[] { 1100, 520, 800, 480, 1100 })
        {
            window.Width = width; window.Height = 720;
            root.Measure(new Size(width, 720)); root.Arrange(new Rect(0, 0, width, 720)); root.UpdateLayout();
            var close = (FrameworkElement)window.FindName("CloseWindowButton");
            if (close is not null && close.TranslatePoint(new Point(close.ActualWidth, 0), root).X > width + 1)
                throw new Exception("Window close button escaped the viewport after resizing Doctor.");
            if (view.ActualWidth < 100 || view.ActualHeight < 100) throw new Exception("Doctor regression fixture must render visible content.");
            if (view.ActualWidth > width + 1) throw new Exception($"Doctor content {view.ActualWidth}, root {root.ActualWidth}, window {window.ActualWidth} exceeds viewport {width}.");
        }
        var toast = new ToastPresenter();
        var copyText = CopyableText.Create(@"C:\one\bin" + "\n" + @"C:\two\bin", toast);
        if (copyText.Inlines.OfType<System.Windows.Documents.Hyperlink>().Count() != 2)
            throw new Exception("Each path must have an independent copy target.");
        string? copied = null;
        if (!ClipboardCopyService.TryCopyAsync("exact value", value => copied = value).GetAwaiter().GetResult() || copied != "exact value")
            throw new Exception("Copy service must preserve the exact text.");
        var attempts = 0;
        var copyFailed = Task.Run(() => ClipboardCopyService.TryCopyAsync("private text", _ => {
            Interlocked.Increment(ref attempts); throw new System.Runtime.InteropServices.COMException("Clipboard busy");
        })).GetAwaiter().GetResult();
        if (copyFailed || attempts != 3) throw new Exception("Clipboard failures must have bounded retries and no false success.");
        toast.Show("Text copied");
        if (toast.Visibility != Visibility.Visible || toast.IsHitTestVisible)
            throw new Exception("Toast must show feedback without intercepting interaction.");
        // Verify Persian RTL switch works cleanly without throwing.
        UiText.Select(UiLanguage.Persian, persist: false);
        if (view.FlowDirection != FlowDirection.RightToLeft)
            throw new Exception("DoctorView must switch to RightToLeft in Persian UI.");
        UiText.Select(UiLanguage.English, persist: false);
        window.Close();
        Console.WriteLine("PASS Doctor zero startup work, singleton tab, dual-theme rendering, and RTL localization");
    }

    private static async Task CheckDoctorDependencyLogic()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rtl-doctor-deps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var (output, expected) in new (string, string?)[] {
                ("v24.14.0", "24.14.0"), ("v22.18.0", "22.18.0"), ("v14.0.0", "14.0.0"),
                ("Node.js v24.14.0\r\n", "24.14.0"), ("v1.13.5", "1.13.5"),
                ("Python 3.13.2", "3.13.2"), ("git version 2.52.0.windows.1", "2.52.0"),
                ("5.1.26100.4652", "5.1.26100.4652"), ("v24.0.0-rc.1", "24.0.0-rc.1"),
                ("prefixv24.14.0", null), ("24.14.0.1.2", null), ("no version", null) })
                if (DoctorToolProbe.ExtractVersion(output) != expected)
                    throw new Exception("Version parser lost or misread a major version: " + output);
            var versionBin = Path.Combine(dir, "version-fixture"); Directory.CreateDirectory(versionBin);
            await File.WriteAllTextAsync(Path.Combine(versionBin, "node.exe"), "not executed: injected runner");
            var modernNode = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "v24.14.0", false)),
                () => versionBin, () => versionBin, includeStandardDirectories: false);
            var nodeVersion = await modernNode.ProbeAsync("node", "Windows", true, "18.0.0", default);
            if (nodeVersion.Version != "24.14.0" || nodeVersion.MeetsMinimumVersion != true)
                throw new Exception("A modern Node installation must not be reported below Node 18.");
            var oldNode = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "v14.0.0", false)),
                () => versionBin, () => versionBin, includeStandardDirectories: false);
            if ((await oldNode.ProbeAsync("node", "Windows", true, "18.0.0", default)).MeetsMinimumVersion != false)
                throw new Exception("A genuinely old Node installation must still be flagged.");
            var fakeBin = Path.Combine(dir, "bin");
            Directory.CreateDirectory(fakeBin);
            var oldBunInstall = Environment.GetEnvironmentVariable("BUN_INSTALL");
            try
            {
                Environment.SetEnvironmentVariable("BUN_INSTALL", dir);
                await File.WriteAllTextAsync(Path.Combine(fakeBin, "bun.cmd"), "@echo bun fixture");
                var bunProbe = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "1.3.0", false)),
                    () => "", () => "");
                var bun = await bunProbe.ProbeAsync("bun", "Windows", true, null, default);
                if (!bun.Found || !bun.Runnable || !bun.AllPaths.Contains(Path.Combine(fakeBin, "bun.cmd")))
                    throw new Exception("BUN_INSTALL and npm-style Bun shims must be detected outside PATH.");
            }
            finally { Environment.SetEnvironmentVariable("BUN_INSTALL", oldBunInstall); }
            var claudeExe = Path.Combine(fakeBin, "claude.exe");
            await File.WriteAllTextAsync(claudeExe, "native");

            // Case 1: Native Claude Code installed, NO Node/npm/Python -> Node and Python must be Optional (NOT Failed).
            var providersNativeClaude = AgentCatalog.All.Select(d => (IAgentProvider)new DoctorStubAgentProvider(d,
                d.Id == "claude"
                    ? new AgentSnapshot("claude", "Windows", AgentState.Installed, [new(claudeExe, "2.1.0", "Native", true)], DateTimeOffset.UtcNow)
                    : new AgentSnapshot(d.Id, "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow))).ToArray();
            using var mgr1 = new AgentManager(dir, providersNativeClaude);
            foreach (var d in AgentCatalog.All) await mgr1.DetectAsync(d.Id, "Windows", null, default);

            // ToolProbe with empty PATH/no node/no npm/no python
            var emptyProbe = new DoctorToolProbe(
                (_, _, _, _) => Task.FromResult((1, "", false)),
                () => fakeBin,
                () => fakeBin,
                includeStandardDirectories: false);
            var svc1 = new DiagnosticService(mgr1, new DoctorCache(dir),
                [new DependenciesCheck()], toolProbe: emptyProbe);
            var snap1 = await svc1.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (snap1.Results.Any(r => r.Status == DiagnosticStatus.Failed))
                throw new Exception("Native Claude Code without Node.js/npm/Python must NOT report Failed dependencies.");

            var priorityService = new DiagnosticService(mgr1, new DoctorCache(Path.Combine(dir, "priority")),
                [new PackageManagersCheck(), new DevelopmentToolsCheck()], toolProbe: emptyProbe);
            var prioritySnapshot = await priorityService.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            var missingNpm = prioritySnapshot.Results.Single(r => r.Id == "pkg.npm");
            var missingGit = prioritySnapshot.Results.Single(r => r.Id == "tools.git");
            if (missingNpm.Status != DiagnosticStatus.Failed || missingNpm.Importance != DependencyImportance.Required ||
                missingGit.Status != DiagnosticStatus.Warning || prioritySnapshot.Summary.OverallStatus != DiagnosticStatus.Failed)
                throw new Exception("Missing npm must always be critical, with Git a warning even for native-only agents.");
            var npmRepair = missingNpm.SafeRemediations.Single(r => r.Kind == DiagnosticRemediationKind.Command);
            var fallbackPlan = await npmRepair.BuildPlan!(dir, mgr1, default);
            if (fallbackPlan.Verify is null || fallbackPlan.Method != "Official nodejs.org MSI (SHA256 and signature verified)")
                throw new Exception("npm installation must work without WinGet and independently verify npm.");
            var wingetPlan = DoctorNpmInstaller.Plan(Path.Combine(fakeBin, "winget.exe"), dir);
            if (!wingetPlan.Arguments.Contains("OpenJS.NodeJS.LTS") || wingetPlan.Verify is null ||
                !DoctorNpmInstaller.OfficialInstaller.Contains("Get-AuthenticodeSignature") || !DoctorNpmInstaller.OfficialInstaller.Contains("SHASUMS256.txt"))
                throw new Exception("npm repair must install the exact package or verify the official MSI, never an arbitrary remote command.");
            // Export for syntax-only validation by the test shell. Never execute the installer in tests.
            Directory.CreateDirectory("artifacts/ai-benchmarks");
            await File.WriteAllTextAsync("artifacts/ai-benchmarks/npm-installer-syntax.ps1", DoctorNpmInstaller.OfficialInstaller);
            await File.WriteAllTextAsync("artifacts/ai-benchmarks/git-installer-syntax.ps1", DoctorGitInstaller.OfficialInstaller);
            if (!missingGit.SafeRemediations.Any(r => r.BuildPlan is not null) || DoctorGitInstaller.Plan(null, dir).Verify is null)
                throw new Exception("Missing Git must offer quick installation and real version verification even without WinGet.");

            var suggestionsDir = Path.Combine(dir, "suggestions"); Directory.CreateDirectory(suggestionsDir);
            await File.WriteAllTextAsync(Path.Combine(suggestionsDir, "winget.exe"), "not executed");
            var suggestionProcesses = 0;
            var suggestionProbe = new DoctorToolProbe((_, _, _, _) => { suggestionProcesses++; return Task.FromResult((0, "1.0.0", false)); },
                () => suggestionsDir, () => suggestionsDir, includeStandardDirectories: false);
            var sharedSuggestions = new RtlTerminal.Tools.ToolDetectionService(suggestionProbe, Path.Combine(dir, "shared-tool-cache"), () => suggestionsDir);
            var suggestionsService = new DiagnosticService(mgr1, new DoctorCache(Path.Combine(dir, "suggestions-cache")), [new SuggestedToolsCheck(sharedSuggestions)], toolProbe: suggestionProbe);
            var suggestions = await suggestionsService.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (suggestionProcesses != 0 || suggestions.Summary.Failed != 0 || suggestions.Results.Length != SuggestedToolsCheck.Tools.Count ||
                suggestions.Results.Any(r => r.Status != DiagnosticStatus.NotChecked))
                throw new Exception("Quick Scan must show the complete optional registry without probing unchecked tools.");
            await File.WriteAllTextAsync(Path.Combine(suggestionsDir, "ffmpeg.exe"), "not executed");
            await sharedSuggestions.ObserveAsync("ffmpeg", "Windows", false, default);
            var located = await suggestionsService.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (located.Results.Single(r => r.Id == "suggested.ffmpeg").Status == DiagnosticStatus.Passed || suggestionProcesses != 0)
                throw new Exception("File existence alone cannot verify a suggested executable as runnable.");
            await sharedSuggestions.ObserveAsync("ffmpeg", "Windows", true, default);
            var installedSuggestion = await suggestionsService.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (installedSuggestion.Results.Single(r => r.Id == "suggested.ffmpeg").Status != DiagnosticStatus.Passed ||
                installedSuggestion.Results.Single(r => r.Id == "suggested.ffmpeg").SafeRemediations.Any(r => r.Kind == DiagnosticRemediationKind.Command))
                throw new Exception("Installed suggested tools must not offer a redundant installation.");
            var toolInstaller = new RtlTerminal.Tools.ToolInstallationService(sharedSuggestions, Path.Combine(dir, "managed-tools"));
            var partialRepair = await toolInstaller.PlanAsync(RtlTerminal.Tools.ToolRegistry.Find("ffprobe")!, "Windows", dir, default);
            if (!partialRepair.Portable || partialRepair.Command is not null)
                throw new Exception("A missing FFprobe beside runnable FFmpeg must offer verified distribution repair, avoiding a redundant WinGet install.");
            File.Delete(Path.Combine(suggestionsDir, "ffmpeg.exe"));
            await sharedSuggestions.InvalidateAsync(["ffmpeg"], default);
            var command = (await toolInstaller.PlanAsync(RtlTerminal.Tools.ToolRegistry.Find("ffprobe")!, "Windows", dir, default)).Command!;
            if (!command.Arguments.Contains("--exact") || !command.Arguments.Contains("winget") ||
                !command.Arguments.Contains("Gyan.FFmpeg") || command.Verify is null || await command.Verify(default))
                throw new Exception("Shared FFmpeg installation must use an exact reviewed ID and independently verify missing FFprobe.");
            await File.WriteAllTextAsync(Path.Combine(suggestionsDir, "ffprobe.exe"), "not executed");
            if (await command.Verify(default)) throw new Exception("FFprobe alone cannot verify the shared media distribution.");
            await File.WriteAllTextAsync(Path.Combine(suggestionsDir, "ffmpeg.exe"), "not executed");
            if (!await command.Verify(default)) throw new Exception("Package verification must succeed only after both executables run.");
            var missingWingetProbe = new DoctorToolProbe((_, _, _, _) => throw new Exception("Unexpected process"), () => "", () => "", includeStandardDirectories: false);
            var noManagerService = new DiagnosticService(mgr1, new DoctorCache(Path.Combine(dir, "suggestions-no-winget")), [new SuggestedToolsCheck()], toolProbe: missingWingetProbe);
            var noManager = await noManagerService.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (noManager.Results.Any(r => r.SafeRemediations.Any(a => a.Kind == DiagnosticRemediationKind.Command)))
                throw new Exception("No one-click installer can be advertised when WinGet is unavailable.");
            // Case 2: npm-installed Codex CLI with missing Node.js/npm -> MUST report Failed for Node.js and npm.
            var codexCmd = Path.Combine(fakeBin, "codex.cmd");
            await File.WriteAllTextAsync(codexCmd, "@echo off");
            var providersNpmCodex = AgentCatalog.All.Select(d => (IAgentProvider)new DoctorStubAgentProvider(d,
                d.Id == "codex"
                    ? new AgentSnapshot("codex", "Windows", AgentState.Installed, [new(codexCmd, "0.174.0", "npm", true)], DateTimeOffset.UtcNow)
                    : new AgentSnapshot(d.Id, "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow))).ToArray();
            using var mgr2 = new AgentManager(Path.Combine(dir, "m2"), providersNpmCodex);
            foreach (var d in AgentCatalog.All) await mgr2.DetectAsync(d.Id, "Windows", null, default);
            var svc2 = new DiagnosticService(mgr2, new DoctorCache(Path.Combine(dir, "c2")),
                [new DependenciesCheck()], toolProbe: emptyProbe);
            var snap2 = await svc2.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (!snap2.Results.Any(r => r.Id == "dep.node" && r.Status == DiagnosticStatus.Failed) ||
                !snap2.Results.Any(r => r.Id == "dep.npm" && r.Status == DiagnosticStatus.Failed))
                throw new Exception("npm-installed Codex without Node.js/npm must fail required dependencies.");

            // Case 3: Unknown installation method + runnable -> Passed (not error)
            var unknownProvider = AgentCatalog.All.Select(d => (IAgentProvider)new DoctorStubAgentProvider(d,
                d.Id == "opencode"
                    ? new AgentSnapshot("opencode", "Windows", AgentState.Installed, [new(claudeExe, "1.0.0", "Unknown", true)], DateTimeOffset.UtcNow)
                    : new AgentSnapshot(d.Id, "Windows", AgentState.NotInstalled, [], DateTimeOffset.UtcNow))).ToArray();
            using var mgr3 = new AgentManager(Path.Combine(dir, "m3"), unknownProvider);
            foreach (var d in AgentCatalog.All) await mgr3.DetectAsync(d.Id, "Windows", null, default);
            var svc3 = new DiagnosticService(mgr3, new DoctorCache(Path.Combine(dir, "c3")),
                [new AiAgentsDiagnosticCheck()], toolProbe: emptyProbe);
            var snap3 = await svc3.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            var opencodeResult = snap3.Results.Single(r => r.Id == "agent.opencode");
            if (opencodeResult.Status != DiagnosticStatus.Passed)
                throw new Exception("Runnable agent with Unknown installation method must be Passed.");

            // Case 4: Reusable EvaluateRequirementsAsync (for future Skills/MCP Servers) + WSL quick scan isolation
            var customReqs = new[]
            {
                new DiagnosticRequirement("skill.node", "node", "Node.js", DependencyImportance.Required, "Needed by MCP Server", "Test MCP", "20.0.0"),
                new DiagnosticRequirement("skill.wsl-only", "python", "Python", DependencyImportance.Required, "WSL-only tool", "Linux Skill", SupportedEnvironments: ["Ubuntu"])
            };
            var evalWin = await svc1.EvaluateRequirementsAsync(customReqs, "Windows", DiagnosticScanMode.Quick, dir);
            if (evalWin.Single(r => r.Id == "skill.wsl-only").Status != DiagnosticStatus.NotApplicable)
                throw new Exception("Environment-scoped requirement must be NotApplicable on Windows.");

            var wslQuick = await svc1.EvaluateRequirementsAsync(customReqs, "Ubuntu", DiagnosticScanMode.Quick, dir);
            if (wslQuick.Any(r => r.Status != DiagnosticStatus.NotChecked))
                throw new Exception("Quick Scan on WSL must not start WSL or execute probes.");

            // Case 5: Timeout probe returns Unknown (never NotInstalled/Failed)
            var timeoutProbe = new DoctorToolProbe(
                (_, _, _, _) => Task.FromResult((-1, "", true)),
                () => Path.GetDirectoryName(Environment.ProcessPath)!,
                () => Path.GetDirectoryName(Environment.ProcessPath)!);
            var probeTimeout = await timeoutProbe.ProbeAsync(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!, "Windows", true, null, default);
            // Probe for system cmd.exe with simulated timeout:
            var cmdTimeout = await timeoutProbe.ProbeAsync("cmd", "Windows", true, null, default);
            if (!cmdTimeout.TimedOut || !cmdTimeout.Found)
                throw new Exception("Timed-out tool probe must retain Found=true and TimedOut=true.");

            Console.WriteLine("PASS context-aware dependencies, native vs npm logic, unknown-method pass, reusable requirement engine, WSL Quick Scan isolation, and timeout handling");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static async Task CheckDoctorFaultIsolationAndCache()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rtl-doctor-faults-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cacheDir = Path.Combine(dir, "cache");
            Directory.CreateDirectory(cacheDir);
            await File.WriteAllTextAsync(Path.Combine(cacheDir, "doctor-v2.json"), "{corrupt json!!!");

            var cache = new DoctorCache(cacheDir);
            if (await cache.GetAsync("Windows", default) is not null)
                throw new Exception("Corrupt Doctor cache must degrade gracefully to null.");

            using var mgr = new AgentManager(dir);
            var svc = new DiagnosticService(mgr, cache, [new ThrowingDiagnosticCheck(), new TerminalIntegrationCheck()]);
            var snap = await svc.ScanAsync("Windows", DiagnosticScanMode.Quick, dir);
            if (!snap.Results.Any(r => r.CheckId == "fault-injection" && r.Status == DiagnosticStatus.Unknown) ||
                !snap.Results.Any(r => r.CheckId == "terminal-integration" && r.Status == DiagnosticStatus.Passed))
                throw new Exception("Throwing check must be isolated and not block independent checks.");

            // Cache round-trip + sanitization
            var cached = await cache.GetAsync("Windows", default);
            if (cached is null || !cached.Results.All(r => r.FromCache))
                throw new Exception("Doctor cache round-trip failed.");
            var faultDetail = cached.Results.Single(r => r.CheckId == "fault-injection").Details ?? "";
            if (faultDetail.Contains("sk-proj-secret", StringComparison.Ordinal))
                throw new Exception("Secrets leaked into cached Doctor details.");

            // Cancellation check
            using var cts = new CancellationTokenSource();
            var cancelSvc = new DiagnosticService(mgr, new DoctorCache(Path.Combine(dir, "c2")), [new SlowDiagnosticCheck(), new TerminalIntegrationCheck()]);
            cts.CancelAfter(100);
            var cancelledSnap = await cancelSvc.ScanAsync("Windows", DiagnosticScanMode.Quick, dir, ct: cts.Token);
            if (!cancelledSnap.Cancelled || !cancelledSnap.Results.Any(r => r.Status == DiagnosticStatus.Cancelled))
                throw new Exception("Cancelled scan must report Cancelled status without crashing.");

            Console.WriteLine("PASS Doctor fault isolation, corrupt cache recovery, secret-free caching, and cancellation");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static async Task CheckDoctorNetworkConfigPrivacy()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rtl-doctor-net-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // Network exception classifications
            var dns = NetworkDiagnosticCheck.ClassifyHttpException(new HttpRequestException("Host unknown", new SocketException((int)SocketError.HostNotFound)));
            var tls = NetworkDiagnosticCheck.ClassifyHttpException(new HttpRequestException("TLS failed", new AuthenticationException("Bad cert")));
            var refused = NetworkDiagnosticCheck.ClassifyHttpException(new HttpRequestException("Refused", new SocketException((int)SocketError.ConnectionRefused)));
            if (!dns.Contains("DNS", StringComparison.OrdinalIgnoreCase) ||
                !tls.Contains("TLS", StringComparison.OrdinalIgnoreCase) ||
                !refused.Contains("refused", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Network error classification failed.");

            var okProbe = await NetworkDiagnosticCheck.ProbeHttpsEndpointAsync(
                () => new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))),
                "https://registry.npmjs.org/@openai/codex/latest",
                default);
            if (okProbe.Status != DiagnosticStatus.Passed)
                throw new Exception("HTTP 200 endpoint probe should pass.");

            var forbiddenProbe = await NetworkDiagnosticCheck.ProbeHttpsEndpointAsync(
                () => new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))),
                "https://api.github.com/repos/anthropics/claude-code/releases/latest",
                default);
            if (forbiddenProbe.Status != DiagnosticStatus.Warning)
                throw new Exception("HTTP 403 endpoint probe should warn rather than report full internet outage.");

            // Config structural validation + zero secret exposure
            var badJson = Path.Combine(dir, "bad.json");
            await File.WriteAllTextAsync(badJson, "{ \"api_key\": \"sk-proj-verysecret123456789\", broken ");
            var jsonCheck = ConfigurationCheck.ValidateJsonStructure("cfg.bad", "Bad Config", badJson, "claude", DateTimeOffset.UtcNow);
            if (jsonCheck.Status != DiagnosticStatus.Failed || (jsonCheck.Details ?? "").Contains("verysecret", StringComparison.Ordinal))
                throw new Exception("Malformed JSON must fail structurally without leaking file contents.");

            var goodJson = Path.Combine(dir, "good.json");
            await File.WriteAllTextAsync(goodJson, "{ \"theme\": \"dark\", \"token\": \"ghp_supersecret1234567890\" }");
            var goodCheck = ConfigurationCheck.ValidateJsonStructure("cfg.good", "Good Config", goodJson, "claude", DateTimeOffset.UtcNow);
            if (goodCheck.Status != DiagnosticStatus.Passed)
                throw new Exception("Valid JSON config must pass.");

            // Report privacy & redaction
            var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var reportSnap = new DiagnosticReportSnapshot(
                "Windows",
                DiagnosticScanMode.Deep,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                false,
                [
                    new("priv.1", "network", DiagnosticCategory.Network, "Windows", DiagnosticStatus.Warning,
                        "Proxy Check",
                        $"Proxy http://alice:topsecret@proxy.local:8080 for {Path.Combine(userHome, ".codex")} failed with Bearer abcd1234efgh5678 and sk-proj-secret1234567890",
                        Details: "api_key=my_secret_value_123",
                        TargetPath: Path.Combine(userHome, ".codex", "config.toml"),
                        CheckedAt: DateTimeOffset.UtcNow)
                ]);
            var md = DoctorReportBuilder.BuildMarkdown(reportSnap, anonymize: true);
            if (md.Contains("topsecret", StringComparison.Ordinal) ||
                md.Contains("abcd1234efgh5678", StringComparison.Ordinal) ||
                md.Contains("sk-proj-secret", StringComparison.Ordinal) ||
                md.Contains("my_secret_value_123", StringComparison.Ordinal) ||
                md.Contains(userHome, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Diagnostic report leaked sensitive credentials or personal user profile path.");

            Console.WriteLine("PASS network error classification, config structural validation, and report privacy redaction");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void CheckDoctorRemediationAndConPty()
    {
        // PATH staleness detection using injected path providers (no machine registry mutation)
        var dir = Path.Combine(Path.GetTempPath(), "rtl-doctor-rem-" + Guid.NewGuid().ToString("N"));
        var extraDir = Path.Combine(dir, "extra");
        Directory.CreateDirectory(extraDir);
        try
        {
            var probe = new DoctorToolProbe(
                (_, _, _, _) => Task.FromResult((0, "1.0.0", false)),
                () => Path.GetTempPath(), // intentionally missing machine/user dirs
                () => Path.GetTempPath() + ";" + extraDir);
            var analysis = probe.AnalyzeWindowsPath(new Dictionary<string, AgentSnapshot>());
            if (!analysis.ProcessPathStale)
                throw new Exception("Stale process PATH must be detected when persisted PATH differs.");
            if (!DoctorToolProbe.DirectoryActuallyExists(extraDir + Path.DirectorySeparatorChar))
                throw new Exception("Existing directory with trailing separator must be recognized.");
            if (DoctorToolProbe.ClassifyDirectoryError(5) != DirectoryAccessState.AccessDenied ||
                DoctorToolProbe.ClassifyDirectoryError(53) != DirectoryAccessState.Unknown ||
                DoctorToolProbe.ClassifyDirectoryError(21) != DirectoryAccessState.Unknown ||
                DoctorToolProbe.ClassifyDirectoryError(2) != DirectoryAccessState.Missing ||
                DoctorToolProbe.ClassifyDirectoryError(3) != DirectoryAccessState.Missing)
                throw new Exception("Only explicit file/path-not-found errors may be classified as missing.");
            if (DoctorToolProbe.ProbeDirectoryState(@"\\offline-server\share\bin") != DirectoryAccessState.Unknown ||
                DoctorToolProbe.ProbeDirectoryState("%RTL_NONEXISTENT_VARIABLE_TEST%\\bin") != DirectoryAccessState.Unknown)
                throw new Exception("Unavailable network paths and unresolved variables must not be reported as obsolete.");
            var unknownDir = Path.Combine(dir, "unverified");
            var unknownProbe = new DoctorToolProbe(processPathProvider: () => unknownDir,
                directoryProbe: _ => DirectoryAccessState.Unknown);
            var unknownAnalysis = unknownProbe.AnalyzeWindowsPath(new Dictionary<string, AgentSnapshot>());
            if (unknownAnalysis.NonExistentEntries.Length != 0 || !unknownAnalysis.UnverifiedEntries.Contains(unknownDir))
                throw new Exception("Unverified entries must never appear in missing-folder cleanup suggestions.");
            var removedPath = DoctorPathRepair.RemoveMissing(@"C:\keep;  C:\obsolete ;\\server\bin;C:\locked;;", [@"C:\obsolete", @"\\server\bin", @"C:\locked"],
                path => path.Contains("obsolete") ? DirectoryAccessState.Missing : path.Contains("locked") ? DirectoryAccessState.AccessDenied : DirectoryAccessState.Unknown);
            if (removedPath != @"C:\keep;\\server\bin;C:\locked;;")
                throw new Exception("PATH cleanup must remove only confirmed selected missing entries and preserve unrelated raw formatting, unknown paths and permissions.");
            if (DoctorPathRepair.RemoveMissing(@"C:\recreated", [@"C:\recreated"], _ => DirectoryAccessState.Exists) != @"C:\recreated" ||
                DoctorPathRepair.RemoveMissing(null, [], _ => DirectoryAccessState.Missing) is not null)
                throw new Exception("Recreated directories and previously absent PATH must be preserved.");
            var missingDir = Path.Combine(dir, "does-not-exist");
            var missingCheckProbe = new DoctorToolProbe(
                (_, _, _, _) => Task.FromResult((0, "1.0.0", false)),
                () => extraDir + ";" + missingDir,
                () => extraDir + ";" + missingDir);
            using var mgr = new AgentManager(Path.Combine(dir, "mgr"));
            var pathOnlySvc = new DiagnosticService(mgr, new DoctorCache(Path.Combine(dir, "cache")), [new PathEnvironmentCheck()], toolProbe: missingCheckProbe);
            var pathSnap = pathOnlySvc.ScanAsync("Windows", DiagnosticScanMode.Quick, dir).GetAwaiter().GetResult();
            var missingResult = pathSnap.Results.FirstOrDefault(r => r.Id == "path.missing-dirs");
            if (missingResult is null || !missingResult.SafeRemediations.Any(r => r.Kind == DiagnosticRemediationKind.InternalRepair && r.Apply is not null))
                throw new Exception("Confirmed missing PATH directories must expose an executable repair.");
            if (missingResult.Status != DiagnosticStatus.Optional)
                throw new Exception("Unused non-existent PATH folders must be informational Optional rather than Warning.");

            // Access-denied PATH directory and tool probe must be reported explicitly, never skipped or disguised as missing.
            var lockedDir = Path.Combine(dir, "locked-tools");
            var accessProbe = new DoctorToolProbe(
                (_, _, _, _) => throw new UnauthorizedAccessException("Access to the path is denied."),
                () => extraDir + ";" + lockedDir,
                () => extraDir + ";" + lockedDir,
                includeStandardDirectories: false,
                directoryProbe: p => string.Equals(p.TrimEnd('\\'), lockedDir, StringComparison.OrdinalIgnoreCase)
                    ? DirectoryAccessState.AccessDenied
                    : DoctorToolProbe.ProbeDirectoryState(p));
            var accessSvc = new DiagnosticService(mgr, new DoctorCache(Path.Combine(dir, "cache-access")),
                [new PathEnvironmentCheck(), new DevelopmentRuntimesCheck()], toolProbe: accessProbe);
            var accessSnap = accessSvc.ScanAsync("Windows", DiagnosticScanMode.Quick, dir).GetAwaiter().GetResult();
            var pathAccess = accessSnap.Results.FirstOrDefault(r => r.Id == "path.access-denied");
            var nodeAccess = accessSnap.Results.FirstOrDefault(r => r.Id == "runtime.node");
            if (pathAccess is null || pathAccess.Status != DiagnosticStatus.Warning || !pathAccess.Details!.Contains(lockedDir, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Access-denied PATH directories must be explicitly reported as Warning.");
            if (nodeAccess is null || nodeAccess.Status != DiagnosticStatus.Warning || !nodeAccess.Summary.Contains("access", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Access-denied tool probe must be reported explicitly rather than skipped as Not Installed.");

            // Real ConPTY command remediation + recheck verification via MainWindow.RunTerminalCommandAsync
            if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            AppTheme.Apply(AppThemeKind.Dark);
            var window = new MainWindow();
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(window.Dispatcher));
            var run = typeof(MainWindow).GetMethod("RunTerminalCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var plan = new CommandPlan(
                Guid.NewGuid(),
                AgentProcesses.PowerShell,
                ["-NoProfile", "-Command", "Write-Output 'doctor-repair-ok'; exit 0"],
                Path.GetTempPath(),
                "Windows",
                "Doctor Repair Test",
                "PowerShell")
            {
                Verify = _ => Task.FromResult(true),
                VerifiedTitle = "Verified: Doctor Repair Test",
                ResultDirectory = Path.GetFullPath("artifacts/ai-test-operations")
            };

            var task = (Task<CommandResult>)run.Invoke(window, [plan, CancellationToken.None])!;
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timeout.Tick += (_, _) => { timeout.Stop(); frame.Continue = false; };
            _ = task.ContinueWith(_ => window.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
            timeout.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            timeout.Stop();
            if (!task.IsCompleted) throw new Exception("Doctor repair ConPTY execution timed out.");
            var res = task.GetAwaiter().GetResult();
            if (res.ExitCode != 0 || res.Verified != true || res.Cancelled)
                throw new Exception("Doctor repair ConPTY execution did not succeed/verify cleanly.");
            window.Close();
            Console.WriteLine("PASS PATH staleness detection and real ConPTY remediation verification");
        }
        finally { Directory.Delete(dir, true); }
    }
}
