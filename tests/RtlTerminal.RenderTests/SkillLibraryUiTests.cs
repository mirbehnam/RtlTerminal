using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static void SkillsPump(Func<bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!ready())
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Skill UI operation did not complete.");
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(2);
        }
    }
    private static void CheckSkillLibraryUi(SkillBundle fixture)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
        var before = (SkillActivity.Views, SkillActivity.Services, SkillActivity.DiskReads, SkillActivity.NetworkRequests, SkillActivity.Parses, SkillActivity.Workers);
        var window = new MainWindow { Width = 1120, Height = 820 };
        if (before != (SkillActivity.Views, SkillActivity.Services, SkillActivity.DiskReads, SkillActivity.NetworkRequests, SkillActivity.Parses, SkillActivity.Workers)) throw new Exception("Skills crossed the MainWindow startup boundary.");
        var directory = Path.Combine(Path.GetTempPath(), "rtl-skills-ui-" + Guid.NewGuid().ToString("N"));
        var transport = new SkillFixtureTransport(fixture);
        using var service = new SkillCatalogService(directory, transport);
        var controller = new SkillLibraryController(service, new SkillInstallService(transport, Path.Combine(directory, "data"), Path.Combine(directory, "home")));
        var timings = new Dictionary<string, double>();
        SkillLibraryView? view = null;
        try
        {
            typeof(MainWindow).GetField("_receivingDetachedTab", flags)!.SetValue(window, true);
            var open = typeof(MainWindow).GetMethod("OpenSkillLibrary", flags)!;
            var count = 0;
            Func<SkillLibraryView> factory = () => { count++; return view = new SkillLibraryView(controller); };
            var opening = System.Diagnostics.Stopwatch.StartNew();
            open.Invoke(window, [factory]); open.Invoke(window, [factory]);
            var tabs = (IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
            if (count != 1 || tabs.Count != 1 || view is null) throw new Exception("Duplicate internal skill tabs.");
            var pane = tabs[0]!.GetType().GetProperty("ActivePane")!.GetValue(tabs[0])!;
            if (pane.GetType().GetProperty("Session")!.GetValue(pane) is not null) throw new Exception("Skills created a ConPTY session.");
            window.Show(); SkillsPump(() => controller.Catalog is not null && !controller.Busy);
            timings["MainWindowAndUncachedLibraryMs"] = opening.Elapsed.TotalMilliseconds;
            if (controller.Error is not null) throw new Exception("Skill UI failed: " + controller.Error);
            var output = Path.GetFullPath("artifacts/skill-library-screenshots"); Directory.CreateDirectory(output);
            void Capture(string name)
            {
                window.UpdateLayout(); var root = (FrameworkElement)window.Content;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            Capture("discover-dark");
            var project = Path.Combine(directory, "project"); Directory.CreateDirectory(project);
            var targetRegistry = new SkillInstallService(transport, Path.Combine(directory, "data"), Path.Combine(directory, "home"));
            var fakeTargets = RtlTerminal.AI.AgentCatalog.All.Select(a => targetRegistry.Target(a.Id)).OfType<SkillTarget>().ToArray();
            typeof(SkillLibraryController).GetProperty("Targets", flags)!.SetValue(controller, fakeTargets);
            var installEntry = controller.Catalog!.Skills.First(s => s.Name == "frontend-design");
            var dialog = new SkillInstallDialog(controller, installEntry, project, view.Resources, loadAgents: () => Task.CompletedTask) { Owner = window };
            try
            {
                dialog.Show(); dialog.UpdateLayout();
                typeof(SkillInstallDialog).GetField("globalOption", flags)!.GetValue(dialog)!.GetType().GetProperty("IsChecked")!.SetValue(typeof(SkillInstallDialog).GetField("globalOption", flags)!.GetValue(dialog), true);
                var checkboxes = FindVisuals<CheckBox>(dialog).ToArray();
                if (checkboxes.Length != fakeTargets.Length || checkboxes.Any(c => !c.IsEnabled)) throw new Exception("Global chooser did not show one enabled checkbox per detected supported agent.");
                checkboxes[0].IsChecked = true;
                ((RadioButton)typeof(SkillInstallDialog).GetField("projectOption", flags)!.GetValue(dialog)!).IsChecked = true;
                var radios = FindVisuals<RadioButton>(dialog).ToArray();
                if (radios.Count(r => r.GroupName == "ProjectAgent" && r.IsChecked == true) != 1) throw new Exception("Project installation must select one agent.");
                ((RadioButton)typeof(SkillInstallDialog).GetField("globalOption", flags)!.GetValue(dialog)!).IsChecked = true;
                if (!FindVisuals<CheckBox>(dialog).Any(c => c.IsChecked == true)) throw new Exception("Global choices were lost while switching scopes.");
                foreach (var box in FindVisuals<CheckBox>(dialog)) box.IsChecked = false;
                dialog.UpdateLayout(); var dialogRoot = (FrameworkElement)dialog;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialogRoot.ActualWidth), (int)Math.Ceiling(dialogRoot.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(dialogRoot); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, "install-global-dialog.png")); encoder.Save(stream);
            }
            finally { dialog.Close(); }
            var registered = new SkillInstallRecord(Guid.NewGuid().ToString("N"), installEntry.Id, installEntry.DisplayName, installEntry.Publisher,
                installEntry.SourceIdentity, installEntry.Revision, installEntry.ContentId, controller.Catalog.Version, "codex", "Windows", "User",
                Path.Combine(directory, "home", ".agents", "skills", installEntry.Name), DateTimeOffset.UtcNow, installEntry.Integrity);
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, new[] { registered });
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); window.UpdateLayout();
            var uninstall = FindVisuals<Button>(view).FirstOrDefault(b => Equals(b.Content, "Uninstall"));
            if (uninstall?.Foreground != view.FindResource("AiFailedBadgeForegroundBrush") || !FindVisuals<TextBlock>(view).Any(t => t.Text == "✓" && t.Foreground == view.FindResource("AiInstalledBadgeForegroundBrush"))) throw new Exception("Managed installation must show a green check and red Uninstall action.");
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, System.Array.Empty<SkillInstallRecord>());
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); window.UpdateLayout();
            var requests = transport.Requests;
            var input = FindVisuals<TextBox>(view).First(); var search = System.Diagnostics.Stopwatch.StartNew(); input.Text = "pdf";
            timings["SearchAndCardConstructionMs"] = search.Elapsed.TotalMilliseconds;
            if (transport.Requests != requests) throw new Exception("Search used network.");
            Capture("search-dark"); input.Text = "";
            var detail = controller.Catalog!.Skills.First(s => s.Featured);
            typeof(SkillLibraryView).GetField("detail", flags)!.SetValue(view, detail);
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); Capture("details-dark");
            foreach (var section in new[] { "Packs", "Sources", "Installed", "Updates" })
            {
                var task = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, [section])!;
                SkillsPump(() => task.IsCompleted); task.GetAwaiter().GetResult(); Capture(section.ToLowerInvariant() + "-dark");
            }
            var discover = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, ["Discover"])!; SkillsPump(() => discover.IsCompleted);
            AppTheme.Apply(AppThemeKind.Light); Capture("discover-light");
            UiText.Select(UiLanguage.Persian, false); window.Width = 680; window.UpdateLayout(); Capture("discover-persian-narrow");
            UiText.Select(UiLanguage.Arabic, false); Capture("discover-arabic-narrow");
            if (view.FlowDirection != FlowDirection.RightToLeft || UiText.Get("Skill Library") == "Skill Library") throw new Exception("Missing Skills localization.");
            var beforeClose = transport.Requests;
            transport.Fail = true;
            var failed = controller.RefreshAsync(); SkillsPump(() => failed.IsCompleted);
            if (controller.Catalog is null || controller.Error is null) throw new Exception("Offline UI lost cached content or hid error.");
            Capture("offline-cached"); transport.Fail = false;
            using (var cold = new SkillCatalogService(directory, transport))
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew(); var read = cold.CachedAsync(CancellationToken.None); SkillsPump(() => read.IsCompleted);
                timings["ValidatedPersistentCacheReadMs"] = elapsed.Elapsed.TotalMilliseconds;
                if (read.GetAwaiter().GetResult() is null) throw new Exception("Reopening valid cache failed.");
            }
            var memoryOpen = System.Diagnostics.Stopwatch.StartNew();
            using (var reopened = new SkillLibraryView(new SkillLibraryController(service, new SkillInstallService(transport, Path.Combine(directory, "data"), Path.Combine(directory, "home")))))
            { reopened.Measure(new Size(1080, 700)); reopened.Arrange(new Rect(0, 0, 1080, 700)); }
            timings["ReopenShellConstructionMs"] = memoryOpen.Elapsed.TotalMilliseconds;
            var memoryRead = System.Diagnostics.Stopwatch.StartNew(); service.CachedAsync(CancellationToken.None).GetAwaiter().GetResult();
            timings["InMemoryCatalogReadMs"] = memoryRead.Elapsed.TotalMilliseconds;
            File.WriteAllText(Path.Combine(output, "timings.json"), System.Text.Json.JsonSerializer.Serialize(timings));
            beforeClose = transport.Requests;
            view.Dispose();
            if (beforeClose != transport.Requests) throw new Exception("Disposal triggered network.");
            Console.WriteLine("PASS MainWindow zero-Skills-startup counters, single internal tab, no ConPTY, native offline catalog, local search, five navigation views, themes, RTL and actual WPF screenshots: " + output);
        }
        finally
        {
            view?.Dispose(); window.Hide(); window.Close();
            UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }
    private static IEnumerable<T> FindVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); if (child is T found) yield return found; foreach (var nested in FindVisuals<T>(child)) yield return nested; }
    }
}
