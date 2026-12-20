using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.AI;
using RtlTerminal.Downloads;
using RtlTerminal.Tools;

internal static partial class Program
{
    private sealed class SlowToolStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        { await Task.Delay(25, ct); return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 8192)], ct); }
    }
    private static void CheckSuggestedToolsUi()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var context = SynchronizationContext.Current; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var locale = UiText.Current; UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
        var root = Path.Combine(Path.GetTempPath(), "rtl-tools-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var output = Path.GetFullPath("artifacts/doctor-tools-screenshots"); Directory.CreateDirectory(output);
        var window = new MainWindow { Width = 1120, Height = 920, Left = -20000, Top = -20000, ShowActivated = false };
        typeof(MainWindow).GetField("_receivingDetachedTab", flags)!.SetValue(window, true);
        object Call(string method, params object?[] args) => typeof(MainWindow).GetMethods(flags).Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(window, args)!;
        var profile = Enum.ToObject(typeof(MainWindow).GetNestedType("TerminalProfile", flags)!, 0);
        var pane = Call("CreatePane", profile);
        var tab = Activator.CreateInstance(typeof(MainWindow).GetNestedType("TerminalTab", flags)!, pane)!;
        var tabs = (IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!; tabs.Add(tab);
        void SetContent(UIElement content, string title)
        {
            tab.GetType().GetProperty("InternalContent")!.SetValue(tab, content);
            tab.GetType().GetProperty("CustomTitle")!.SetValue(tab, title); Call("ShowTab", tab);
        }
        void Await(Task task) { SkillsPump(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        void Capture(string name, double dpi = 96)
        {
            window.UpdateLayout(); var surface = (FrameworkElement)window.Content;
            var image = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth * dpi / 96), (int)Math.Ceiling(surface.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
            image.Render(surface); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
        }
        using var manager = new AgentManager(Path.Combine(root, "agents"), []);
        var diagnostics = new DiagnosticService(manager, new DoctorCache(Path.Combine(root, "doctor-cache")), checks: []);
        SuggestedToolsView? tools = null;
        ToolDetectionService? viewDetection = null; ToolInstallationService? viewInstaller = null;
        using var doctor = new DoctorView((_, _) => throw new Exception("Unexpected command"), root, manager, diagnostics,
            target => tools = new SuggestedToolsView((_, _) => throw new Exception("Unexpected command"), root, target, viewDetection, viewInstaller));
        try
        {
            SetContent(doctor, "AI Setup Doctor"); window.Show();
            SkillsPump(() => (DiagnosticReportSnapshot?)typeof(DoctorView).GetField("snapshot", flags)!.GetValue(doctor) is not null);
            foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
            {
                AppTheme.Apply(theme); window.UpdateLayout();
                var metrics = Descendants(doctor).OfType<Border>().Where(b => b.Tag is string tag && tag.StartsWith("DoctorMetric:")).ToArray();
                foreach (var metric in metrics)
                {
                    var text = Descendants(metric).OfType<TextBlock>().ToArray();
                    var foreground = ((SolidColorBrush)doctor.FindResource("ChromeForegroundBrush")).Color;
                    if (text.Any(t => ((SolidColorBrush)t.Foreground).Color != foreground)) throw new Exception("Doctor summary text inherited a wrong foreground.");
                    var action = metric.Parent as ContentPresenter;
                    if (action?.TemplatedParent is Button button) { button.IsEnabled = false; window.UpdateLayout(); button.IsEnabled = true; }
                }
                Capture("overview-" + theme.ToString().ToLowerInvariant());
            }
            var bin = Path.Combine(root, "bin"); Directory.CreateDirectory(bin);
            foreach (var command in new[] { "ffmpeg", "jq", "winget" }) File.WriteAllText(Path.Combine(bin, command + ".exe"), "not executed");
            var probeCount = 0;
            var probe = new DoctorToolProbe((_, _, _, _) => { probeCount++; return Task.FromResult((0, "tool 7.1.0", false)); }, () => bin, () => bin, false);
            var detection = new ToolDetectionService(probe, Path.Combine(root, "detections"), () => bin);
            foreach (var id in new[] { "ffmpeg", "ffprobe", "jq" }) Await(detection.ObserveAsync(id, "Windows", true, default));
            viewDetection = detection; doctor.ShowSuggested(true);
            Await(tools!.LoadCachedAsync()); AppTheme.Apply(AppThemeKind.Dark); Capture("suggested-dark");
            var cards = Descendants(tools).OfType<Border>().Where(b => b.Tag is string tag && tag.StartsWith("Tool:")).ToArray();
            if (cards.Length > 12 || cards.Count(c => Equals(c.Tag, "Tool:ffmpeg")) != 1 || cards.Any(c => Equals(c.Tag, "Tool:ffprobe")))
                throw new Exception("The inventory must render incrementally and show one shared FFmpeg package card.");
            var ffmpeg = cards.Single(c => Equals(c.Tag, "Tool:ffmpeg"));
            if (!Descendants(ffmpeg).OfType<TextBlock>().Any(t => t.Text.Contains("FFprobe: Not installed")) ||
                Descendants(ffmpeg).OfType<Button>().Count(b => Equals(b.Content, "Install")) != 1)
                throw new Exception("The shared card lost independent FFprobe state or has duplicate install actions.");
            var expander = Descendants(ffmpeg).OfType<Expander>().Single(); expander.IsExpanded = true; Capture("ffmpeg-ffprobe-details");
            var category = (ComboBox)typeof(SuggestedToolsView).GetField("categories", flags)!.GetValue(tools)!;
            category.SelectedItem = category.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "Documents & PDF")); Capture("category-documents");
            category.SelectedIndex = 0;
            var search = (TextBox)typeof(SuggestedToolsView).GetField("search", flags)!.GetValue(tools)!;
            var before = probeCount; search.Text = "jq"; Capture("installed-search"); search.Text = "MediaInfo"; Capture("missing-search");
            if (probeCount != before) throw new Exception("Local search or category selection launched a process.");
            search.Text = ""; AppTheme.Apply(AppThemeKind.Light); Capture("suggested-light");
            UiText.Select(UiLanguage.Persian, false); window.Width = 680; Capture("suggested-persian-narrow", 144);
            if (tools.FlowDirection != FlowDirection.RightToLeft || tools.ActualWidth > ((FrameworkElement)window.Content).ActualWidth)
                throw new Exception("Persian/narrow layout overflows or loses RTL.");
            UiText.Select(UiLanguage.English, false); window.Width = 1120; AppTheme.Apply(AppThemeKind.Dark);
            var preview = new ToolInstallationPlan(ToolRegistry.Find("ffprobe")!, "Windows", "Current user", "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip", Path.Combine(root, "preview"), null, true);
            tools.ShowPreview(preview); Capture("installation-preview");
            tools.Dispose();
            var managed = Path.Combine(root, "managed"); var destinationBin = Path.Combine(managed, "ffmpeg-distribution", "bin");
            var directProbe = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "ffmpeg version 7.1.0", false)), () => destinationBin, () => destinationBin, false);
            var directDetection = new ToolDetectionService(directProbe, Path.Combine(root, "direct-cache"), () => destinationBin);
            var archive = ToolArchive(("ffmpeg-test/bin/ffmpeg.exe", new byte[128 * 1024], 0), ("ffmpeg-test/bin/ffprobe.exe", new byte[128 * 1024], 0));
            var hash = Convert.ToHexString(SHA256.HashData(archive));
            DownloadService Factory() => new(new HttpClient(new DownloadFixture((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = request.RequestUri!.AbsolutePath.EndsWith(".sha256") ? new ByteArrayContent(Encoding.ASCII.GetBytes(hash)) : new StreamContent(new SlowToolStream(archive)) }))));
            var installer = new ToolInstallationService(directDetection, managed, Factory, Path.Combine(root, "download-cache"), _ => { });
            viewDetection = directDetection; viewInstaller = installer;
            typeof(DoctorView).GetField("suggestedView", flags)!.SetValue(doctor, null); doctor.ShowSuggested(true);
            Await(tools!.LoadCachedAsync());
            var planning = installer.PlanAsync(ToolRegistry.Find("ffmpeg")!, "Windows", root, default, true); Await(planning);
            var installation = tools.InstallAsync(planning.Result);
            SkillsPump(() => installation.IsCompleted || Descendants(tools).OfType<ProgressBar>().Any(p => !p.IsIndeterminate && p.Value > 0 && p.Value < 100));
            if (installation.IsCompleted) throw new Exception("No real download progress appeared before completion.");
            Capture("download-progress"); Await(installation); Capture("installed-package");
            var llvm = Directory.CreateDirectory(Path.Combine(root, "LLVM", "bin")).FullName;
            var compilerPath = Path.Combine(llvm, "clang++.exe"); File.WriteAllText(compilerPath, "inert fixture");
            var compilerProbe = new DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "clang version 23.1.4", false)),
                () => "", () => "", toolDirectories: id => id == "clang" ? [llvm] : []);
            var compilerDetection = new ToolDetectionService(compilerProbe, Path.Combine(root, "compiler-cache"), () => "empty-path");
            DiagnosticResult? requestedRepair = null;
            var finishRepair = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var repairAttempt = 0;
            using var compilerView = new SuggestedToolsView((_, _) => throw new Exception("Unexpected compiler command"), root, "Windows",
                compilerDetection, repairPath: async item =>
                {
                    requestedRepair = item;
                    var attempt = ++repairAttempt;
                    if (attempt == 1) await finishRepair.Task;
                    else if (attempt == 2) throw new IOException("Controlled PATH repair failure");
                    else throw new OperationCanceledException();
                });
            SetContent(compilerView, "Compiler PATH");
            Await(compilerView.LoadCachedAsync());
            Await((Task)typeof(SuggestedToolsView).GetMethod("CheckAsync", flags)!.Invoke(compilerView, [ToolRegistry.Find("clang")!])!);
            var pathButton = Descendants(compilerView).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "ToolAddToPath-clang");
            Capture("compiler-outside-path"); pathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => requestedRepair is not null);
            if (requestedRepair!.TargetPath != compilerPath || requestedRepair.SafeRemediations.Single().Apply is null)
                throw new Exception("The compiler PATH button did not route to the existing repair flow.");
            if (pathButton.IsEnabled || pathButton.Content is not StackPanel)
                throw new Exception("PATH button did not show pending repair feedback.");
            finishRepair.TrySetResult();
            SkillsPump(() => pathButton.IsEnabled && pathButton.Content is not StackPanel);
            pathButton = Descendants(compilerView).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "ToolAddToPath-clang");
            pathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => repairAttempt == 2 && pathButton.IsEnabled && pathButton.Content is not StackPanel);
            pathButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => repairAttempt == 3 && pathButton.IsEnabled && pathButton.Content is not StackPanel);
            Console.WriteLine("PASS Add to PATH spinner is restored after completion, repair failure and cancellation; no real PATH changes");
            Console.WriteLine("PASS Doctor and Suggested Tools actual WPF screenshots, light/dark summary foreground, local search/categories, partial bundle, incremental cards, RTL/resize, verified compiler PATH action and controlled download progress: " + output);
        }
        finally
        {
            tools?.Dispose(); window.Close(); UiText.Select(locale, false); SynchronizationContext.SetSynchronizationContext(context);
            Directory.Delete(root, true);
        }
    }
}
