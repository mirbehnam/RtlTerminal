using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RtlTerminal;

internal static partial class Program
{
    [STAThread]
    private static void Main()
    {
        try { Run(); }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            Environment.ExitCode = 1;
        }
    }
    private static void Run()
    {
        if (Environment.GetCommandLineArgs().Contains("--probe-error-mode")) { Console.WriteLine(ProbeProcessLaunch.GetErrorMode()); return; }
        if (Environment.GetCommandLineArgs().Contains("--native-probe-tests"))
        {
            var before = ProbeProcessLaunch.GetErrorMode();
            var child = RtlTerminal.AI.DoctorToolProbe.RunProcessBoundedAsync(Environment.ProcessPath!, ["--probe-error-mode"], Environment.CurrentDirectory, default).GetAwaiter().GetResult();
            if (child.Code != 0 || !uint.TryParse(child.Text.Trim(), out var mode) || (mode & 0x8003u) != 0x8003u || ProbeProcessLaunch.GetErrorMode() != before)
                throw new Exception("Diagnostic child error-mode inheritance or parent restoration failed.");
            Console.WriteLine("PASS native diagnostic error mode inherited; parent error mode restored");
            var result = new RtlTerminal.AI.DoctorToolProbe(useSharedCache: false).ProbeAsync("ffprobe", "Windows", true, null, default).GetAwaiter().GetResult();
            Console.WriteLine($"Live FFprobe: runnable={result.Runnable}; path={result.Path}; detail={result.Error ?? result.Version}");
            if (result.BrokenFirstPath is not null) Console.WriteLine($"Broken PATH copy: {result.BrokenFirstPath}; {result.BrokenFirstError}");
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--tool-infrastructure-tests")) { CheckToolInfrastructure().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--tool-installation-tests")) { CheckToolInstallations().GetAwaiter().GetResult(); CheckArtifactResume().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--suggested-tools-ui-tests")) { CheckSuggestedToolsUi(); return; }
        if (Environment.GetCommandLineArgs().Contains("--administrator-window-tests")) { CheckAdministratorWindow(); return; }
        if (Environment.GetCommandLineArgs().Contains("--live-pane-tests"))
        {
            if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            AppTheme.Apply(AppThemeKind.Dark);
            CheckLivePaneSessions(); return;
        }
        if (Environment.GetCommandLineArgs().Contains("--ai-agents-tests")) { CheckAiUi(); CheckAiAutoUpdates(); CheckAiCommandHost(); CheckAiCore().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--ai-doctor-tests")) { CheckDoctorUi(); CheckAgentFailureFeedback(); CheckDoctorWindowMovement(); CheckDoctorDependencyLogic().GetAwaiter().GetResult(); CheckDoctorFaultIsolationAndCache().GetAwaiter().GetResult(); CheckDoctorNetworkConfigPrivacy().GetAwaiter().GetResult(); CheckDoctorPathCompletion().GetAwaiter().GetResult(); CheckDoctorRemediationAndConPty(); return; }
        if (Environment.GetCommandLineArgs().Contains("--ai-launch-tests")) { CheckAgentLaunchUi(); if (ShellProfiles.IsPowerShell7Available) CheckAgentLaunchUi("PowerShell7"); CheckAgentLaunchCore().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--ai-shell-benchmark")) { BenchmarkShellLaunch().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--shell-profile-tests")) { if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; AppTheme.Apply(AppThemeKind.Dark); CheckWslProfiles(); CheckShellProfiles(); return; }
        if (Environment.GetCommandLineArgs().Contains("--ai-detection-probe")) { ProbeAiDetection().GetAwaiter().GetResult(); return; }
        var voiceWorker = Array.IndexOf(Environment.GetCommandLineArgs(), "--voice-worker-fixture");
        if (voiceWorker >= 0)
        {
            Environment.ExitCode = VoiceWorker.Run(Environment.GetCommandLineArgs()[voiceWorker + 1],
                Environment.GetCommandLineArgs()[voiceWorker + 2],
                Environment.GetCommandLineArgs().ElementAtOrDefault(voiceWorker + 3));
            return;
        }
        var streamWorker = Array.IndexOf(Environment.GetCommandLineArgs(), "--voice-stream-worker");
        if (streamWorker >= 0)
        {
            Environment.ExitCode = VoiceStreamWorker.Run(Environment.GetCommandLineArgs()[streamWorker + 1],
                Environment.GetCommandLineArgs()[streamWorker + 2],
                Environment.GetCommandLineArgs().ElementAtOrDefault(streamWorker + 3));
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--voice-input-tests"))
        {
            CheckVoiceDialog();
            CheckVoiceInput().GetAwaiter().GetResult();
            return;
        }
        var voiceProbe = Array.IndexOf(Environment.GetCommandLineArgs(), "--voice-cpu-probe");
        if (voiceProbe >= 0) { ProbeVoiceCpu(Environment.GetCommandLineArgs().Skip(voiceProbe + 1).ToArray()); return; }
        var streamProbe = Array.IndexOf(Environment.GetCommandLineArgs(), "--voice-stream-probe");
        if (streamProbe >= 0) { ProbeVoiceStream(Environment.GetCommandLineArgs().Skip(streamProbe + 1).ToArray()).GetAwaiter().GetResult(); return; }
        var voiceInstall = Array.IndexOf(Environment.GetCommandLineArgs(), "--voice-install-probe");
        if (voiceInstall >= 0) { ProbeVoiceInstall(Environment.GetCommandLineArgs().Skip(voiceInstall + 1).ToArray()); return; }
        if (Environment.GetCommandLineArgs().Contains("--cli-lab-tests")) { CheckCliLab(); return; }
#if CLI_TEST_LAB
        if (Environment.GetCommandLineArgs().Contains("--agent-screenshots")) { CaptureAgentScreenshots(); return; }
        if (Environment.GetCommandLineArgs().Contains("--shift-enter-live")) { ProbeCliLab(shiftEnter: true).GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--codex-shift-enter-live")) { CheckCodexShiftEnter().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--cli-lab-live")) { ProbeCliLab().GetAwaiter().GetResult(); return; }
#endif
        if (Environment.GetCommandLineArgs().Contains("--claude-demo")) { RunClaudeDemo(); return; }
        if (Environment.GetCommandLineArgs().Contains("--claude-ui-probe")) { ProbeClaudeUi(); return; }
        if (Environment.GetCommandLineArgs().Contains("--claude-layout-tests")) { CheckClaudeLayout(); return; }
        if (Environment.GetCommandLineArgs().Contains("--opentui-probe")) { ProbeOpenTuiPersian(); return; }
        if (Environment.GetCommandLineArgs().Contains("--tab-color-tests")) { CheckTabMenusAndColors(); return; }
        if (Environment.GetCommandLineArgs().Contains("--tab-history-tests")) { CheckTabHistoryFeatures(); return; }
        if (Environment.GetCommandLineArgs().Contains("--quick-input-fluent-tests")) { CheckQuickInputFluent(); return; }
        if (Environment.GetCommandLineArgs().Contains("--net10-tests")) { CheckNet10Compatibility(); return; }
        if (Environment.GetCommandLineArgs().Contains("--bell-tests")) { CheckTerminalBell(); return; }
        if (Environment.GetCommandLineArgs().Contains("--quick-input-tests")) { CheckQuickInput(); return; }
        if (Environment.GetCommandLineArgs().Contains("--quick-input-cli-probe")) { ProbeQuickInputClis().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--optional-font-tests")) { CheckOptionalFonts(Environment.GetCommandLineArgs().Contains("--live")); return; }
        if (Environment.GetCommandLineArgs().Contains("--terminal-settings-tests")) { CheckTerminalSettings(); return; }
        if (Environment.GetCommandLineArgs().Contains("--terminal-rendering-regression-tests")) { CheckTerminalRenderingRegressions(); return; }
        if (Environment.GetCommandLineArgs().Contains("--voice-service-tests")) { CheckVoiceInput().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--performance-tests")) { CheckPerformanceLogging(); return; }
        if (Environment.GetCommandLineArgs().Contains("--tab-overflow-tests")) { CheckTabOverflow(); return; }
        if (Environment.GetCommandLineArgs().Contains("--window-close-tests")) { CheckWindowCloseConfirmation(); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-status-tests")) { CheckProxyStatus(); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-help-tests")) { CheckProxyDefaultsAndHelp(); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-language-tests")) { CheckProxyLanguages(Environment.GetCommandLineArgs().Contains("--visuals")); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-conflict-probe")) { CheckWinHttpConflictProbe(); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-operation-tests")) { CheckProxyOperations(Environment.GetCommandLineArgs().Contains("--visuals")); return; }
        if (Environment.GetCommandLineArgs().Contains("--proxy-tests")) { CheckProxyManager(); return; }
        if (Environment.GetCommandLineArgs().Contains("--startup-directory-tests")) { CheckStartupDirectories(); return; }
        if (Environment.GetCommandLineArgs().Contains("--browse-directory-tests")) { CheckBrowseDirectory(); return; }
        if (Environment.GetCommandLineArgs().Contains("--shortcut-guide-tests")) { CheckShortcutGuide(); return; }
        if (Environment.GetCommandLineArgs().Contains("--macro-child")) { MacroTests.Child(); return; }
        if (Environment.GetCommandLineArgs().Contains("--tab-rename-smoke"))
        {
            if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            AppTheme.Apply(AppThemeKind.Dark);
            CheckTabRename(live: true); return;
        }
        var wslProbe = Array.IndexOf(Environment.GetCommandLineArgs(), "--wsl-path-probe");
        if (wslProbe >= 0) { WslPathProbe.Run(Environment.GetCommandLineArgs()[wslProbe + 1]); return; }
        var wslLaunchProbe = Array.IndexOf(Environment.GetCommandLineArgs(), "--wsl-launch-probe");
        if (wslLaunchProbe >= 0) { WslLaunchProbe.Run(Environment.GetCommandLineArgs()[wslLaunchProbe + 1]); return; }
        if (Environment.GetCommandLineArgs().Contains("--screenshots"))
        {
            ScreenshotCapture.Run();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--window-smoke"))
        {
            WindowStateSmoke.Run();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--conpty-child")) { ConPtyPersianProbe.Child(); return; }
        if (Environment.GetCommandLineArgs().Contains("--conpty-persian")) { ConPtyPersianProbe.Run(); return; }
        if (Environment.GetCommandLineArgs().Contains("--cpp-tools-live")) { InspectCppToolsLive().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--cpp-tool-tests")) { CheckCppToolDetection().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-pack-ui-tests")) { CheckSkillLibraryUi(SkillFixture()); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-pack-tests")) { CheckSkillPacks(RtlTerminal.Skills.SkillIntegrity.Validate(SkillFixture())).GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--helper-policy-tests")) { CheckHelperInstallationPolicy().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--doctor-path-tests")) { CheckDoctorPathCompletion().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--codex-repair-paste-tests")) { CheckCodexRepairAndPaste().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--codex-paste-live")) { CheckCodexPasteLive().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-archive-tests")) { CheckSkillArchiveAndMediaRecovery().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-channel-tests")) { CheckSkillChannels().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-update-tests")) { CheckSkillUpdates().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-library-tests")) { CheckSkillLibrary().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--install-cpp-production")) { InstallPackInUi("cpp-video-animation-production", globalScope: true, userInstallation: true); return; }
        if (Environment.GetCommandLineArgs().Contains("--install-video-creator")) { InstallPackInUi("video-creator"); return; }
        if (Environment.GetCommandLineArgs().Contains("--install-image-graphics"))
        {
            InstallPackInUi("image-graphics-studio", globalScope: true, userInstallation: Environment.GetCommandLineArgs().Contains("--user-installation")); return;
        }
        if (Environment.GetCommandLineArgs().Contains("--install-browser-quality"))
        {
            InstallPackInUi("browser-quality", globalScope: true, userInstallation: Environment.GetCommandLineArgs().Contains("--user-installation")); return;
        }
        if (Environment.GetCommandLineArgs().Contains("--install-document-processing"))
        {
            InstallPackInUi("document-processing", Environment.GetCommandLineArgs().Contains("--global"));
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--cpp-pack-live")) { InspectCppPackLive().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-catalog-live")) { CheckLiveSkillCatalog().GetAwaiter().GetResult(); return; }
        if (Environment.GetCommandLineArgs().Contains("--skill-install-user")) { InstallUserSampleSkill().GetAwaiter().GetResult(); return; }
        UiText.Select(UiLanguage.English, persist: false);
        CheckAdministratorWindow();
        CheckNet10Compatibility();
        CheckTerminalBell();
        CheckProxyManager();
        CheckProxyStatus();
        CheckProxyDefaultsAndHelp();
        CheckProxyOperations();
        CheckProxyLanguages();
        CheckStartupDirectories();
        CheckBrowseDirectory();
        CheckShortcutGuide();
        CheckUiLanguages();
        CheckWindowStatus();
        CheckProfileChrome();
        CheckTabRename();
        MacroTests.Run().GetAwaiter().GetResult();
        MacroV2Tests.Run().GetAwaiter().GetResult();
        CheckMacroUi();
        CheckQuickInput();
        CheckQuickInputFluent();
        CheckDirectoryHistory();
        CheckTabHistoryFeatures();
        CheckTerminalSearchAndZoom();
        CheckBundledFonts();
        var view = new TerminalView
        {
            Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"),
            FontSize = 18, Background = Brushes.Black
        };
        var buffer = new TerminalBuffer(70, 16);
        var snapshot = buffer.Process("╔══════════════════════════════════╗\r\n" +
            "║ OpenCode | Codex | Claude        ║\r\n" +
            "╚══════════════════════════════════╝\r\n" +
            "status: سلام دنیا 123\r\n" +
            "متن فارسی با English و اعداد ۱۲۳\r\n" +
            "\x1b[31mقرمز\x1b[32m سبز\x1b[0m\r\n" +
            "\x1b[44m      \x1b[0m colored spaces\r\n" +
            "👨‍💻 🇮🇷 emoji / https://github.com\r\n" +
            "\x1b[1;3;4mBold italic underline\x1b[0m\r\n" +
            "\x1b[9mStrike\x1b[0m \x1b[7mInverse\x1b[0m");
        Render(view, snapshot, "normal.png");
        var stableDrawing = RowDrawing(view, 3);
        Render(view, buffer.Process(""), "unchanged.png");
        if (!ReferenceEquals(stableDrawing, RowDrawing(view, 3)))
            throw new Exception("Unchanged screen rows were rebuilt");
        var changedLines = snapshot.Lines.ToArray();
        changedLines[3] = changedLines[3] with
        {
            Runs = changedLines[3].Runs.Select(run => run with
            { Style = run.Style with { Underline = true } }).ToArray()
        };
        Render(view, snapshot with { Lines = changedLines }, "style-change.png");
        if (ReferenceEquals(stableDrawing, RowDrawing(view, 3)))
            throw new Exception("Style-only updates did not invalidate row drawing");
        Render(view, snapshot, "normal.png");
        view.SelectAll();
        if (!view.HasSelection) throw new Exception("Select all failed");
        if (!view.GetSelectedText().Contains("status: سلام دنیا 123"))
            throw new Exception("RTL selection did not preserve logical Unicode order");
        Render(view, snapshot, "selected.png");
        view.ClearSelection();
        Render(view, buffer.Process("\x1b[?1049h" +
            "┌──────────────────────────────────────┐\r\n" +
            "│ Hello سلام دنیا                      │\r\n" +
            "└──────────────────────────────────────┘"), "alternate.png");
        Render(view, buffer.Process("\x1b[?1049l"), "restored.png");
        for (int i = 0; i < 5000; i++) snapshot = buffer.Process($"\r\nline {i}");
        Render(view, snapshot, "scrollback.png");
        view.ScrollToVerticalOffset(20000);
        Render(view, snapshot, "scrolled.png");
        if (view.VerticalOffset <= 0) throw new Exception("History scrolling failed");
        Console.WriteLine("PASS renderer layout, RTL fixtures, selection, alternate screen and scrollback smoke tests");
        Console.WriteLine("PASS unchanged-row drawing reuse and style-only cache invalidation");
        CheckGraphicsAndRedraw();
        CheckWindowHeader();
        CheckTabOverflow();
        CheckWindowCloseConfirmation();
        CheckLinksAndMenu();
        CheckWrappedLinks();
        CheckRtlModes();
        CheckClaudeLayout();
        CheckGlyphReuse();
        CheckDialogRedraw();
        CheckCodexPersian();
        CheckItalic();
        CheckThemes();
        CheckPersianWordWrapAndHtml();
        CheckPreviewAndScrollCache();
        CheckLineScrollAndWordCache();
        CheckPanes();
        CheckTabMenusAndColors();
        CheckAutomaticSplit();
        CheckSchemesAcrossPanes();
        CheckThemeSettingsPreview();
        CheckWslProfiles();
        CheckShellProfiles();
        CheckExplorerDirectories();
        CheckLivePaneSessions();
        Render(new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black }, ConPtyPersianProbe.Run(), "native-persian.png");
    }
    private static void CheckItalic()
    {
        var view = new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black };
        var buffer = new TerminalBuffer(70, 16);
        byte[] Pixels(RenderTargetBitmap bitmap)
        {
            var data = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(data, bitmap.PixelWidth * 4, 0);
            return data;
        }
        const string sample = "f j Italic text / متن فارسی";
        var normal = Pixels(Render(view, buffer.Process("\x1b[?25l" + sample), "italic-normal.png"));
        var italic = Pixels(Render(view, buffer.Process("\r\x1b[2K\x1b[3m" + sample), "italic-sgr3.png"));
        if (normal.SequenceEqual(italic)) throw new Exception("SGR 3 did not change rendered text");
        var reset = Pixels(Render(view, buffer.Process("\r\x1b[2K\x1b[23m" + sample), "italic-reset.png"));
        if (!normal.SequenceEqual(reset)) throw new Exception("SGR 23 did not restore normal text");
        view.FontStyle = FontStyles.Italic;
        var preference = Pixels(Render(view, buffer.CaptureSnapshot(), "italic-preference.png"));
        if (normal.SequenceEqual(preference)) throw new Exception("Italic font preference was ignored");
        Console.WriteLine("PASS visible ANSI italic, independent reset and italic font preference");
    }
    private static void CheckCodexPersian()
    {
        // Output collected from installed codex-cli 0.157.1, including ZWNJ.
        const string text = "این یک متن فارسی برای آزمایش ترمینال است.\r\n" +
            "واژه‌های نیم‌فاصله‌دار به‌درستی نمایش داده می‌شوند.\r\n" +
            "فایل README.md را در پوشه پروژه باز کنید.\r\n" +
            "برای دیدن تغییرها دستور git status را اجرا کنید.\r\n" +
            "شماره آزمایش 123 است و نتیجه را بررسی می‌کنیم.\r\n" +
            "فاصله معمولی و نیم‌فاصله را کنار هم می‌بینیم.";
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        foreach (var alternate in new[] { false, true })
        {
            var view = new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black };
            var buffer = new TerminalBuffer(70, 16);
            var snapshot = buffer.Process((alternate ? "\x1b[?1049h" : "") + text);
            Render(view, snapshot, alternate ? "codex-persian-alternate.png" : "codex-persian.png");
            var layouts = (System.Collections.IDictionary)typeof(TerminalView).GetField("_layouts", flags)!.GetValue(view)!;
            var hit = typeof(TerminalView).GetMethod("Hit", flags)!;
            var mouseColumn = typeof(TerminalView).GetMethod("GetLogicalColumn", flags)!;
            foreach (var row in Enumerable.Range(0, 6))
            {
                var layout = layouts[row]!;
                var line = (string)layout.GetType().GetProperty("Text")!.GetValue(layout)!;
                var cells = ((System.Collections.IEnumerable)layout.GetType().GetProperty("Cells")!.GetValue(layout)!).Cast<object>().ToArray();
                double Number(object cell, string name) => (double)cell.GetType().GetProperty(name)!.GetValue(cell)!;
                foreach (var cell in cells)
                {
                    var start = (int)cell.GetType().GetProperty("Start")!.GetValue(cell)!;
                    if (line[start] == ' ' && Math.Abs(Number(cell, "Width") - 10.8) > .01)
                        throw new Exception("Persian word separator lost its cell width");
                }
                var logicalColumn = 0;
                foreach (var cell in cells.OrderBy(cell => (int)cell.GetType().GetProperty("Start")!.GetValue(cell)!))
                {
                    var gridColumns = (int)Math.Round(Number(cell, "GridWidth") / 10.8);
                    if (Number(cell, "Width") > 0 && gridColumns == 1)
                    {
                        var actual = (int)mouseColumn.Invoke(view, new object[] { row, Number(cell, "X") + Number(cell, "Width") / 2 })!;
                        if (actual != logicalColumn)
                            throw new Exception($"TUI mouse column {actual} differs from logical column {logicalColumn}");
                    }
                    logicalColumn += gridColumns;
                }
                foreach (System.Text.RegularExpressions.Match word in System.Text.RegularExpressions.Regex.Matches(line, @"\S+"))
                {
                    var first = cells.First(cell => (int)cell.GetType().GetProperty("Start")!.GetValue(cell)! == word.Index);
                    var last = cells.Where(cell => (int)cell.GetType().GetProperty("Start")!.GetValue(cell)! < word.Index + word.Length)
                        .MaxBy(cell => (int)cell.GetType().GetProperty("Start")!.GetValue(cell)!)!;
                    var rtl = (bool)first.GetType().GetProperty("Rtl")!.GetValue(first)!;
                    var a = ((int Row, int Offset))hit.Invoke(view, new object[] { new Point(Number(first,"X") + (rtl ? Number(first,"Width") - .01 : .01), row * 25 + 12) })!;
                    var b = ((int Row, int Offset))hit.Invoke(view, new object[] { new Point(Number(last,"X") + (rtl ? .01 : Number(last,"Width") - .01), row * 25 + 12) })!;
                    view.SelectionState = (a, b);
                    if (view.GetSelectedText() != word.Value)
                        throw new Exception($"Mouse hit testing selected '{view.GetSelectedText()}' instead of '{word.Value}'");
                }
            }
            view.SelectionState = ((0, 0), (5, text.Split("\r\n")[5].Length));
            if (view.GetSelectedText() != text) throw new Exception("Mixed-text copying changed logical order or spaces");
        }
        Console.WriteLine("PASS real Codex Persian output: spaces, ZWNJ, shaped word hit testing and mixed-text selection");
    }
    private static void CheckDialogRedraw()
    {
        var view = new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black };
        var buffer = new TerminalBuffer(70, 16);
        Render(view, buffer.Process("\x1b[?1049h\x1b[?2026h\x1b[2J\x1b[HWorking\r\nold question\r\nold answer\x1b[?2026l"), "dialog-before.png");
        var updated = buffer.Process("\x1b[?2026h\x1b[H\x1b[JChoose an option:\r\n> Yes\r\n  No\x1b[?2026l");
        var incremental = Render(view, updated, "dialog-after.png");
        view.Clear();
        var fresh = Render(view, updated, "dialog-fresh.png");
        var first = new byte[incremental.PixelWidth * incremental.PixelHeight * 4];
        var second = new byte[first.Length];
        incremental.CopyPixels(first, incremental.PixelWidth * 4, 0);
        fresh.CopyPixels(second, fresh.PixelWidth * 4, 0);
        if (!first.SequenceEqual(second)) throw new Exception("Question redraw retained previous frame pixels");
        Console.WriteLine("PASS synchronized question redraw clears the previous Working frame");
    }
    private static void CheckGlyphReuse()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var view = new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black };
        var buffer = new TerminalBuffer(70, 16);
        Render(view, buffer.Process("ABC      \x1b[4m   \x1b[0m\r\nABC"), "glyph-cache.png");
        var cache = (System.Collections.IDictionary)typeof(TerminalView).GetField("_glyphCache", flags)!.GetValue(view)!;
        var values = cache.Values.Cast<object>().ToArray();
        Render(view, buffer.Process("\x1b[1;1HABC"), "glyph-cache-repeat.png");
        if (values.Length == 0 || !values.All(value => cache.Values.Cast<object>().Any(current => ReferenceEquals(value, current))))
            throw new Exception("Repeated glyph formatting was not retained");
        var layouts = (System.Collections.IDictionary)typeof(TerminalView).GetField("_layouts", flags)!.GetValue(view)!;
        var layout = layouts[0]!;
        var glyphs = ((System.Collections.IEnumerable)layout.GetType().GetProperty("Glyphs")!.GetValue(layout)!).Cast<object>();
        foreach (var glyph in glyphs)
        {
            if ((string)glyph.GetType().GetProperty("Text")!.GetValue(glyph)! != " ") continue;
            var style = (TerminalStyle)glyph.GetType().GetProperty("Style")!.GetValue(glyph)!;
            var formatted = glyph.GetType().GetProperty("Formatted")!.GetValue(glyph);
            if (style.Underline ? formatted is null : formatted is not null)
                throw new Exception("Blank optimization lost decorations or shaped plain spaces");
        }
        view.FontSize = 20;
        Render(view, buffer.CaptureSnapshot(), "glyph-cache-font.png");
        if (cache.Values.Cast<object>().Any(value => values.Any(old => ReferenceEquals(value, old))))
            throw new Exception("Font change retained old glyph metrics");
        Console.WriteLine("PASS shared glyph cache, unformatted plain spaces, decorated spaces and font invalidation");
    }
    private static void CheckRtlModes()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var view = new TerminalView { Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"), FontSize = 18, Background = Brushes.Black };
        var buffer = new TerminalBuffer(70, 16);
        var snapshot = buffer.Process("سلام English دنیا");
        object Layout() => ((System.Collections.IDictionary)typeof(TerminalView).GetField("_layouts", flags)!.GetValue(view)!)[0]!;
        object[] Items(string name) => ((System.Collections.IEnumerable)Layout().GetType().GetProperty(name)!.GetValue(Layout())!).Cast<object>().ToArray();
        double X(object cell) => (double)cell.GetType().GetProperty("X")!.GetValue(cell)!;
        Render(view, snapshot, "rtl-off.png", smartRtl: false);
        if (!Items("Glyphs").Any(g => (bool)g.GetType().GetProperty("Rtl")!.GetValue(g)! && ((string)g.GetType().GetProperty("Text")!.GetValue(g)!).Contains("سلام")))
            throw new Exception("Smart RTL off must retain joined Persian glyph runs");
        Render(view, snapshot, "rtl-smart.png");
        var positions = Items("Cells").Select(X).ToArray();
        var minimum = positions.Min();
        var alternate = buffer.Process("\x1b[?1049hسلام English دنیا");
        Render(view, alternate, "rtl-alternate.png");
        var alternatePositions = Items("Cells").Select(X).ToArray();
        if (positions.Length != alternatePositions.Length || positions.Zip(alternatePositions).Any(pair =>
            Math.Abs((pair.First - minimum) - (pair.Second - alternatePositions.Min())) > .01))
            throw new Exception("Default/Codex alternate-screen ordering changed");
        if (positions.Length != alternatePositions.Length || !Items("Glyphs").Any(g => (bool)g.GetType().GetProperty("Rtl")!.GetValue(g)!))
            throw new Exception("Alternate screen must preserve local Persian shaping");
        buffer.PreserveTuiGrid = true;
        var framed = buffer.Process("\x1b[2J\x1b[H│ menu │ سلام English دنیا │ status │");
        Render(view, framed, "rtl-tui-grid.png");
        var tuiCells = Items("Cells");
        double At(int offset) => X(tuiCells.Single(c => (int)c.GetType().GetProperty("Start")!.GetValue(c)! == offset));
        if (At(framed.Lines[0].Text.IndexOf("English", StringComparison.Ordinal)) >= At(framed.Lines[0].Text.IndexOf("سلام", StringComparison.Ordinal)))
            throw new Exception("Persian-first mixed TUI text must reorder inside its widget");
        var logical = ((string)Layout().GetType().GetProperty("Text")!.GetValue(Layout())!);
        foreach (var cell in Items("Cells"))
        {
            var start = (int)cell.GetType().GetProperty("Start")!.GetValue(cell)!;
            if (logical[start] == '│' && Math.Abs(X(cell) - start * 10.8) > .01)
                throw new Exception("Persian input moved a TUI border from its fixed column");
        }
        Render(view, alternate, "rtl-row.png", smartRtl: false, rowRtl: true);
        if (Items("Cells").Select(X).Min() < 100) throw new Exception("Row RTL did not right-align alternate screen text");
        var surface = typeof(TerminalView).GetField("_surface", flags)!.GetValue(view)!;
        int DrawCount() => (int)surface.GetType().GetProperty("RowDrawCount")!.GetValue(surface)!;
        var before = DrawCount();
        Render(view, alternate, "rtl-row-unchanged.png", smartRtl: false, rowRtl: true);
        if (DrawCount() != before) throw new Exception("Unchanged rows were resubmitted to retained visuals");
        var window = new MainWindow();
        var menu = (System.Windows.Controls.MenuItem)window.FindName("RowRtlMenuItem");
        if (menu.IsChecked || (string)menu.Header != "Row RTL") throw new Exception("Row RTL menu name/default incorrect");
        window.Close();
        Console.WriteLine("PASS Persian shaping with Smart RTL off, mixed alternate-screen ordering, opt-in Row RTL and retained visuals");
    }
    private static object RowDrawing(TerminalView view, int row)
    {
        var layouts = (System.Collections.IDictionary)typeof(TerminalView)
            .GetField("_layouts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(view)!;
        var layout = layouts[row] ?? throw new Exception("Visible row not cached");
        return layout.GetType().GetProperty("Drawing")!.GetValue(layout)
            ?? throw new Exception("Row drawing not cached");
    }
    private static void CheckLinksAndMenu()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var window = new MainWindow();
        var view = (TerminalView)window.FindName("TerminalTextBox");
        view.Width = 800; view.Height = 420; view.Padding = new Thickness(0);
        var buffer = new TerminalBuffer(70, 16);
        Render(view, buffer.Process("https://example.com  \x1b[8mhttps://hidden.test\x1b[0m"), "links.png");
        var hit = typeof(TerminalView).GetMethod("LinkAt", flags)!;
        if (hit.Invoke(view, new object[] { new Point(2, 12) }) is not Uri)
            throw new Exception("Link first cell was not detected");
        if (hit.Invoke(view, new object[] { new Point(210, 12) }) is not null ||
            hit.Invoke(view, new object[] { new Point(235, 12) }) is not null)
            throw new Exception("Blank or hidden text was detected as a link");
        var factory = typeof(MainWindow).GetMethod("CreateTerminalContextMenu", flags)!;
        var menu = (System.Windows.Controls.ContextMenu)factory.Invoke(window, null)!;
        if (menu.Items.Count != 8 || ((System.Windows.Controls.MenuItem)menu.Items[0]).IsEnabled)
            throw new Exception("Context menu copy state is incorrect without selection");
        view.SelectAll();
        menu = (System.Windows.Controls.ContextMenu)factory.Invoke(window, null)!;
        if (!((System.Windows.Controls.MenuItem)menu.Items[0]).IsEnabled)
            throw new Exception("Context menu copy is disabled with selected text");
        var guide = new GuideWindow();
        if (!((System.Windows.Controls.TextBlock)guide.FindName("DirectionText")).Text.Contains("Smart RTL"))
            throw new Exception("Guide does not describe current direction setting");
        Console.WriteLine("PASS link hit testing, hidden-link exclusion, context-menu selection state and guide");
    }

    private static void CheckWindowHeader()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        // Instantiate chrome without showing a window or starting any shell.
        var window = new MainWindow();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(MainWindow).GetMethod("ApplyAutoHideMenu", flags)!.Invoke(window, [false, false]);
        var tabs = (System.Collections.IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
        var tabType = typeof(MainWindow).GetNestedType("TerminalTab", System.Reflection.BindingFlags.NonPublic)!;
        var paneType = typeof(MainWindow).GetNestedType("TerminalPane", System.Reflection.BindingFlags.NonPublic)!;
        var profileType = typeof(MainWindow).GetNestedType("TerminalProfile", System.Reflection.BindingFlags.NonPublic)!;
        foreach (var count in new[] { 3, 8 })
        {
            tabs.Clear();
            for (var i = 0; i < count; i++)
                tabs.Add(Activator.CreateInstance(tabType, Activator.CreateInstance(paneType, i + 1, Enum.ToObject(profileType, i % 3),
                    i % 3 == 0 ? "Command Prompt" : i % 3 == 1 ? "PowerShell" : "WSL")));
            typeof(MainWindow).GetField("_activeTab", flags)!.SetValue(window, tabs[count - 1]);
            typeof(MainWindow).GetMethod("RebuildTabStrip", flags)!.Invoke(window, null);
            var root = (FrameworkElement)window.Content;
            var width = count == 3 ? 980 : 480;
            root.Measure(new Size(width, 620)); root.Arrange(new Rect(0, 0, width, 620)); root.UpdateLayout();
            root.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            root.UpdateLayout();
            var add = (FrameworkElement)window.FindName("NewTabButton");
            var location = add.TranslatePoint(new Point(), root);
            if (location.X < 0 || location.X + add.ActualWidth > width - 138)
                throw new Exception("New-tab control is hidden by overflow or caption buttons");
            var preview = (FrameworkElement)window.FindName("HtmlPreviewButton");
            var previewLocation = preview.TranslatePoint(new Point(), root);
            if (preview.ActualWidth < 20 || previewLocation.X < 0 || previewLocation.X + preview.ActualWidth > width || previewLocation.Y > 80)
                throw new Exception("HTML preview button is outside the visible toolbar");
            var scroller = (System.Windows.Controls.ScrollViewer)window.FindName("TabScroller");
            if (count == 8 && scroller.ScrollableWidth <= 0) throw new Exception("Tab overflow is not scrollable");
            var bitmap = new RenderTargetBitmap(width, 80, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create($"artifacts/render-checks/header-{width}.png"); encoder.Save(stream);
        }
        Console.WriteLine("PASS window header layout and persistent new-tab control with tab overflow");
    }
    private static void CheckGraphicsAndRedraw()
    {
        var view = new TerminalView
        {
            Width = 800, Height = 420, FontFamily = new FontFamily("Consolas"),
            FontSize = 18, Background = Brushes.Black
        };
        foreach (var dpi in new[] { 96.0, 120.0, 144.0 })
        {
            var blocks = new TerminalBuffer(70, 16);
            var snapshot = blocks.Process("\x1b[?25l\x1b[38;2;255;0;0m" +
                new string('█', 20) + "\r\n" + new string('█', 20) +
                "\r\n▀▄▌▐▖▗▘▙▚▛▜▝▞▟░▒▓");
            var bitmap = Render(view, snapshot, $"blocks-{dpi}.png", dpi);
            var stride = bitmap.PixelWidth * 4;
            var pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);
            // Check cell boundaries as well as interiors, including the boundary between rows.
            for (var y = 1; y < (int)(49 * dpi / 96); y++)
                for (var x = 1; x < (int)(215 * dpi / 96); x++)
                    if (pixels[y * stride + x * 4 + 2] != 255 || pixels[y * stride + x * 4] != 0)
                        throw new Exception($"Block seam at {x},{y}, DPI {dpi}");
        }
        var status = new TerminalBuffer(70, 16);
        Render(view, status.Process("\x1b[?25lWWorking (0s - esc to interrupt)\r\nold footer"), "status-before.png");
        var updated = status.Process("\x1b[1A\r\x1b[2KWorking 3\x1b[1B\r\x1b[2Knew footer");
        var incremental = Render(view, updated, "status-after.png");
        var widthBefore = view.ViewportWidth;
        view.Clear();
        var fresh = Render(view, updated, "status-fresh.png");
        var first = new byte[incremental.PixelWidth * incremental.PixelHeight * 4];
        var second = new byte[first.Length];
        incremental.CopyPixels(first, incremental.PixelWidth * 4, 0);
        fresh.CopyPixels(second, fresh.PixelWidth * 4, 0);
        if (!first.SequenceEqual(second)) throw new Exception("Incremental redraw retained stale pixels");
        for (var i = 0; i < 50; i++) updated = status.Process("\r\nnext line");
        Render(view, updated, "stable-gutter.png");
        if (view.ViewportWidth != widthBefore) throw new Exception("History changed the terminal viewport width");
        var scroll = (System.Windows.Controls.ScrollViewer)view.Content;
        scroll.ApplyTemplate();
        var scrollbar = (System.Windows.Controls.Primitives.ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
        if (Math.Abs(scrollbar.ActualWidth - 10) > 0.01 || Math.Abs(view.ActualWidth - view.ViewportWidth - 10) > 0.01)
            throw new Exception($"Terminal scrollbar must reserve exactly 10 DIPs: bar={scrollbar.ActualWidth}, reserved={view.ActualWidth - view.ViewportWidth}");
        var track = (System.Windows.Controls.Primitives.Track)scrollbar.Template.FindName("PART_Track", scrollbar);
        track.Thumb.ApplyTemplate();
        var grip = (System.Windows.Controls.Border)track.Thumb.Template.FindName("Grip", track.Thumb);
        if (grip.Width != 2 || track.Thumb.MinHeight < 28 || scrollbar.ActualWidth < grip.Width)
            throw new Exception("Narrow scrollbar lost its compact grip or draggable thumb");
        Console.WriteLine("PASS seamless blocks at 96/120/144 DPI, stale-pixel redraw and stable viewport width");
    }

    private static RenderTargetBitmap Render(TerminalView view, TerminalSnapshot snapshot, string name, double dpi = 96, bool smartRtl = true, bool rowRtl = false)
    {
        view.Present(snapshot, smartRtl, 10.8, 25, false, rowRtl);
        view.Measure(new Size(800, 420)); view.Arrange(new Rect(0, 0, 800, 420));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        var bitmap = new RenderTargetBitmap((int)(800 * dpi / 96), (int)(420 * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        if (!pixels.Where((_, i) => i % 4 != 3).Any(value => value > 40))
            throw new Exception("Renderer produced an empty image");
        Directory.CreateDirectory("artifacts/render-checks");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create("artifacts/render-checks/" + name); encoder.Save(stream);
        return bitmap;
    }
}
