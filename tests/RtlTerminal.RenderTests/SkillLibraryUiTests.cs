using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static void SkillsPump(Func<bool> ready, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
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
        var toolsBefore = (RtlTerminal.Tools.ToolActivity.RegistryBuilds, RtlTerminal.Tools.ToolActivity.DetectionReads, RtlTerminal.Tools.ToolActivity.DetectionProbes, RtlTerminal.Tools.ToolActivity.DownloadServices, RtlTerminal.Tools.ToolActivity.DownloadRequests, RtlTerminal.Tools.ToolActivity.DownloadDiskReads);
        var window = new MainWindow { Width = 1120, Height = 820 };
        if (before != (SkillActivity.Views, SkillActivity.Services, SkillActivity.DiskReads, SkillActivity.NetworkRequests, SkillActivity.Parses, SkillActivity.Workers)) throw new Exception("Skills crossed the MainWindow startup boundary.");
        if (toolsBefore != (RtlTerminal.Tools.ToolActivity.RegistryBuilds, RtlTerminal.Tools.ToolActivity.DetectionReads, RtlTerminal.Tools.ToolActivity.DetectionProbes, RtlTerminal.Tools.ToolActivity.DownloadServices, RtlTerminal.Tools.ToolActivity.DownloadRequests, RtlTerminal.Tools.ToolActivity.DownloadDiskReads)) throw new Exception("Skills dependency integration crossed the shared-tools startup boundary.");
        var directory = Path.Combine(Path.GetTempPath(), "rtl-skills-ui-" + Guid.NewGuid().ToString("N"));
        var transport = new SkillFixtureTransport(fixture);
        using var service = new SkillCatalogService(directory, transport, fixture.Channel);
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
            if (fixture.Channel == SkillCatalogChannel.Current)
            {
                JsonElement[] PackOrder() => ((IEnumerable<JsonElement>)typeof(SkillLibraryView).GetMethod("OrderedPacks", flags)!.Invoke(view, null)!).ToArray();
                if (PackOrder()[0].Text("id") != "cpp-video-animation-production") throw new Exception("Default UI pack order ignored catalog priority.");
                typeof(SkillLibraryView).GetField("sorting", flags)!.SetValue(view, SkillSort.NameDescending);
                typeof(SkillLibraryView).GetField("sortingSelected", flags)!.SetValue(view, true);
                var names = PackOrder().Select(p => p.Text("name")).ToArray();
                if (!names.SequenceEqual(names.OrderDescending(StringComparer.OrdinalIgnoreCase))) throw new Exception("Catalog priority overrode user sorting.");
                typeof(SkillLibraryView).GetField("sorting", flags)!.SetValue(view, SkillSort.MostForked);
                typeof(SkillLibraryView).GetField("sortingSelected", flags)!.SetValue(view, false);
            }
            var output = Path.GetFullPath("artifacts/skill-library-screenshots"); Directory.CreateDirectory(output);
            void Capture(string name)
            {
                window.UpdateLayout(); var root = (FrameworkElement)window.Content;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            if (controller.Catalog!.Version == "0.7.0")
            {
                if (!Equals(typeof(SkillLibraryView).GetField("sorting", flags)!.GetValue(view), SkillSort.MostForked))
                    throw new Exception("The library should initially sort by most forks.");
                typeof(SkillLibraryController).GetProperty("RepositoryStats", flags)!.SetValue(controller, SkillRepositoryStats.Validate(RepositoryStatsFixture()));
                typeof(SkillLibraryView).GetMethod("Changed", flags)!.Invoke(view, null);
                var sortingRequests = transport.Resolutions;
                var sort = FindVisuals<Button>(view).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "SkillSort");
                sort.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => sort.ContextMenu is not null && sort.ContextMenu.IsOpen);
                var stars = sort.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Most stars"));
                stars.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); sort.ContextMenu.IsOpen = false;
                if (!Equals(typeof(SkillLibraryView).GetField("sorting", flags)!.GetValue(view), SkillSort.MostStars) || sortingRequests != transport.Resolutions)
                    throw new Exception("Sort menu failed or triggered network activity.");
                if (!FindVisuals<TextBlock>(view).Any(t => t.Text.Contains("★ ") && t.Text.Contains("Forks")))
                    throw new Exception("Repository statistics missing from actual skill cards.");
            }
            Capture("discover-dark");
            if (controller.Catalog!.Packs.Length > 0 && !FindVisuals<TextBlock>(view).Any(t => t.Text == "Skill Packs"))
                throw new Exception("Discover omitted the native pack shelf.");
            var shelf = FindVisuals<ScrollViewer>(view).Single(s => System.Windows.Automation.AutomationProperties.GetAutomationId(s) == "SkillPacksShelf");
            if (shelf.ScrollableWidth > 0)
            {
                var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
                    { RoutedEvent = UIElement.PreviewMouseWheelEvent };
                shelf.RaiseEvent(wheel);
                SkillsPump(() => shelf.HorizontalOffset > 0);
                if (!wheel.Handled) throw new Exception("Pack shelf did not handle ordinary horizontal wheel scrolling.");
                shelf.ScrollToHorizontalOffset(0);
            }
            var packsMore = FindVisuals<Button>(view).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "SkillPacksMore");
            packsMore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => Equals(typeof(SkillLibraryView).GetField("section", flags)!.GetValue(view), "Packs"));
            var returnToDiscover = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, ["Discover"])!;
            SkillsPump(() => returnToDiscover.IsCompleted);
            if (controller.Catalog!.Version == "0.3.1") CheckSkillPackUi(controller.Catalog, view.Resources, window);
            var project = Path.Combine(directory, "project"); Directory.CreateDirectory(project);
            var targetRegistry = new SkillInstallService(transport, Path.Combine(directory, "data"), Path.Combine(directory, "home"));
            var fakeTargets = RtlTerminal.AI.AgentCatalog.All.Select(a => targetRegistry.Target(a.Id)).OfType<SkillTarget>().ToArray();
            typeof(SkillLibraryController).GetProperty("Targets", flags)!.SetValue(controller, fakeTargets);
            var installEntry = controller.Catalog!.Skills.First(s => s.Name == "frontend-design");
            void CaptureDialog(Window dialogWindow, string name)
            {
                dialogWindow.UpdateLayout();
                var image = new RenderTargetBitmap((int)Math.Ceiling(dialogWindow.ActualWidth), (int)Math.Ceiling(dialogWindow.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                image.Render(dialogWindow); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
                using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
            }
            var dialog = new SkillInstallDialog(controller, installEntry, project, view.Resources, loadAgents: () => Task.CompletedTask) { Owner = window };
            try
            {
                dialog.Show(); SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(dialog)!); dialog.UpdateLayout();
                typeof(SkillInstallDialog).GetField("globalOption", flags)!.GetValue(dialog)!.GetType().GetProperty("IsChecked")!.SetValue(typeof(SkillInstallDialog).GetField("globalOption", flags)!.GetValue(dialog), true);
                SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(dialog)!);
                if (FindVisuals<CheckBox>(dialog).Any(c => c.Content is StackPanel)) throw new Exception("Universal installation still exposes agent selection.");
                var globalDestinations = (System.Collections.IDictionary)typeof(SkillInstallDialog).GetField("destinations", flags)!.GetValue(dialog)!;
                if (globalDestinations.Count < 6) throw new Exception("Universal destinations require no installed agent.");
                CaptureDialog(dialog, "install-global-dialog");
                ((RadioButton)typeof(SkillInstallDialog).GetField("projectOption", flags)!.GetValue(dialog)!).IsChecked = true;
                SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(dialog)!);
                CaptureDialog(dialog, "install-project-dialog");
                if (FindVisuals<RadioButton>(dialog).Any(r => r.GroupName == "ProjectAgent")) throw new Exception("Project mode still selects individual agents.");
                CheckInstallDialogBounds(dialog);
                CaptureDialog(dialog, "install-short-work-area");
            }
            finally { dialog.Close(); }
            // Real WPF dialog and real coordinator, isolated probe and command-host fixtures.
            var bin = Path.Combine(directory, "bin"); Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, "winget.exe"), "not executed");
            var probe = new RtlTerminal.AI.DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "1.0.0", false)), () => bin, () => bin, false);
            var detector = new RtlTerminal.Tools.ToolDetectionService(probe, Path.Combine(directory, "tool-cache"), () => bin);
            var checker = new SkillRequirementService(testProbe: (tool, run, minimum, ct) => detector.ProbeAsync(tool, "Windows", run, minimum, ct));
            var coordinator = new SkillDependencyInstaller(checker, new RtlTerminal.Tools.ToolInstallationService(detector, Path.Combine(directory, "tools"), publishPaths: _ => throw new Exception("Test must not edit PATH")));
            if (controller.Catalog.Skills.FirstOrDefault(x => x.Name == "hyperframes" && x.LocalProfile != null) is { } reviewed)
            {
                var preparation = new SkillInstallDialog(controller, reviewed, project, view.Resources, dependencyInstaller: coordinator) { Owner = window };
                try
                {
                    preparation.Show();
                    SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(preparation)!);
                    var consent = (CheckBox)typeof(SkillInstallDialog).GetField("standard", flags)!.GetValue(preparation)!;
                    var primary = (Button)typeof(SkillInstallDialog).GetField("action", flags)!.GetValue(preparation)!;
                    if (consent.IsChecked == true || !Equals(primary.Content, "Prepare tools"))
                        throw new Exception("Agent deployment was preselected without isolation.");
                    CaptureDialog(preparation, "prepare-hyperframes");
                    if (FindVisuals<TextBlock>(preparation).Any(t => t.IsVisible && t.Text == "Will install"))
                        throw new Exception("Tools-only preparation advertised active skill deployment.");
                    consent.IsChecked = true;
                    if (!Equals(primary.Content, "Install")) throw new Exception("Standard deployment unavailable.");
                    CaptureDialog(preparation, "standard-hyperframes");
                }
                finally { preparation.Close(); }
            }
            var data = System.Text.Json.Nodes.JsonNode.Parse(installEntry.Data.GetRawText())!;
            data["dependencies"] = System.Text.Json.Nodes.JsonNode.Parse("""{"required":[{"id":"system-tool/ffmpeg","name":"FFmpeg","versionConstraint":""},{"id":"system-tool/ffprobe","name":"FFprobe","versionConstraint":""}],"optional":[{"id":"system-tool/imagemagick","name":"ImageMagick","versionConstraint":""}]}""");
            var dependencyEntry = new SkillEntry(System.Text.Json.JsonSerializer.SerializeToElement(data));
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            controller.CommandHost = async (_, ct) => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); return new RtlTerminal.CommandResult(null, true); };
            var dependencyDialog = new SkillInstallDialog(controller, dependencyEntry, project, view.Resources, loadAgents: () => Task.CompletedTask, dependencyInstaller: coordinator) { Owner = window };
            try
            {
                dependencyDialog.Show();
                SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(dependencyDialog)!);
                var selectedTools = (Dictionary<string, CheckBox>)typeof(SkillInstallDialog).GetField("dependencyChoices", flags)!.GetValue(dependencyDialog)!;
                if (selectedTools.Count != 2 || !selectedTools["system-tool/ffmpeg"].IsChecked!.Value || selectedTools["system-tool/imagemagick"].IsChecked!.Value)
                    throw new Exception("Required/optional consent or shared-package selection was incorrect.");
                CaptureDialog(dependencyDialog, "install-missing-dependencies");
                var installButton = (Button)typeof(SkillInstallDialog).GetField("action", flags)!.GetValue(dependencyDialog)!;
                installButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => Equals(installButton.Content, "Confirm install"));
                CaptureDialog(dependencyDialog, "install-command-preview");
                installButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); SkillsPump(() => entered.Task.IsCompleted);
                SkillsPump(() => FindVisuals<TextBlock>(dependencyDialog).Any(t => t.Text == "Installing"));
                CaptureDialog(dependencyDialog, "install-progress");
                if (!window.IsEnabled) throw new Exception("Installer dialog disabled terminal interaction.");
                var cancel = (Button)typeof(SkillInstallDialog).GetField("close", flags)!.GetValue(dependencyDialog)!;
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("finished", flags)!.GetValue(dependencyDialog)!);
                AppTheme.Apply(AppThemeKind.Light); CaptureDialog(dependencyDialog, "install-light");
                AppTheme.Apply(AppThemeKind.Dark);
            }
            finally { dependencyDialog.Close(); }
            UiText.Select(UiLanguage.Persian, false);
            var persianDialog = new SkillInstallDialog(controller, dependencyEntry, project, view.Resources, loadAgents: () => Task.CompletedTask, dependencyInstaller: coordinator) { Owner = window };
            try
            {
                persianDialog.Show(); SkillsPump(() => (bool)typeof(SkillInstallDialog).GetField("requirementsReady", flags)!.GetValue(persianDialog)!);
                if (persianDialog.FlowDirection != FlowDirection.RightToLeft || UiText.Get("Required tools").Contains('?')) throw new Exception("Missing dependency RTL localization.");
                CaptureDialog(persianDialog, "install-persian");
                CheckInstallDialogBounds(persianDialog);
                AppTheme.Apply(AppThemeKind.Light);
                CaptureDialog(persianDialog, "install-persian-short-light");
                AppTheme.Apply(AppThemeKind.Dark);
            }
            finally { persianDialog.Close(); UiText.Select(UiLanguage.English, false); }

            var registered = new SkillInstallRecord(Guid.NewGuid().ToString("N"), installEntry.Id, installEntry.DisplayName, installEntry.Publisher,
                installEntry.SourceIdentity, installEntry.Revision, installEntry.ContentId, controller.Catalog.Version, "codex", "Windows", "User",
                Path.Combine(directory, "home", ".agents", "skills", installEntry.Name), DateTimeOffset.UtcNow, installEntry.Integrity);
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, new[] { registered });
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); window.UpdateLayout();
            var uninstall = FindVisuals<Button>(view).FirstOrDefault(b => Equals(b.Content, "Uninstall"));
            if (uninstall?.Foreground != view.FindResource("AiFailedBadgeForegroundBrush") || !FindVisuals<TextBlock>(view).Any(t => t.Text == "✓" && t.Foreground == view.FindResource("AiInstalledBadgeForegroundBrush"))) throw new Exception("Managed installation must show a green check and red Uninstall action.");
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, new[] { registered, registered with { InstallationId = Guid.NewGuid().ToString("N"), AgentId = "claude", Scope = "Project", ProjectDirectory = project, Destination = Path.Combine(project, ".claude", "skills", installEntry.Name) } });
            var installedPage = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, ["Installed"])!;
            SkillsPump(() => installedPage.IsCompleted);
            // SelectAsync reads isolated inventory; restore controlled legacy records before rendering.
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, new[] { registered, registered with { InstallationId = Guid.NewGuid().ToString("N"), AgentId = "claude", Scope = "Project", ProjectDirectory = project, Destination = Path.Combine(project, ".claude", "skills", installEntry.Name) } });
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null);
            if (FindVisuals<Button>(view).Count(b => Equals(b.Content, "Uninstall")) != 1) throw new Exception("Inventory did not group multiple agents/scopes into one skill.");
            Capture("installed-unified");
            var more = FindVisuals<Expander>(view).Single(e => Equals(e.Header, "More information"));
            if (more.IsExpanded) throw new Exception("Installed skill details should start collapsed.");
            var backToDiscover = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, ["Discover"])!; SkillsPump(() => backToDiscover.IsCompleted);
            typeof(SkillLibraryController).GetProperty("Installed", flags)!.SetValue(controller, System.Array.Empty<SkillInstallRecord>());
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); window.UpdateLayout();
            var requests = transport.Requests;
            var input = FindVisuals<TextBox>(view).First(); var search = System.Diagnostics.Stopwatch.StartNew(); input.Text = "pdf";
            timings["SearchAndCardConstructionMs"] = search.Elapsed.TotalMilliseconds;
            if (transport.Requests != requests) throw new Exception("Search used network.");
            Capture("search-dark"); input.Text = "";
            var detail = controller.Catalog!.Skills.FirstOrDefault(s => s.LocalProfile != null && s.Name == "hyperframes") ?? controller.Catalog!.Skills.First(s => s.Featured);
            typeof(SkillLibraryView).GetField("detail", flags)!.SetValue(view, detail);
            typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null); Capture("details-dark");
            foreach (var section in new[] { "Packs", "Sources", "Installed", "Updates" })
            {
                var task = (Task)typeof(SkillLibraryView).GetMethod("SelectAsync", flags)!.Invoke(view, [section])!;
                SkillsPump(() => task.IsCompleted); task.GetAwaiter().GetResult(); Capture(section.ToLowerInvariant() + "-dark");
                if (section == "Packs" && controller.Catalog!.Version == "0.7.0")
                {
                    var independent = controller.Catalog.Packs.Single(p => p.Text("id") == "ui-ux-pro-max");
                    typeof(SkillLibraryView).GetField("pack", flags)!.SetValue(view, independent);
                    typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null);
                    if (!FindVisuals<TextBlock>(view).Any(t => t.Text.StartsWith("nextlevelbuilder/ui-ux-pro-max-skill") && t.Text.Contains("★")))
                        throw new Exception("Independent pack details omitted its own repository statistics.");
                    Capture("independent-pack-dark");
                    typeof(SkillLibraryView).GetField("pack", flags)!.SetValue(view, null);
                }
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
            using (var cold = new SkillCatalogService(directory, transport, fixture.Channel))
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

    private static void CheckInstallDialogBounds(SkillInstallDialog dialog)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            var work = new Rect(-1280 * scale, -600 * scale, 1280 * scale, 600 * scale);
            var fitted = WindowWorkArea.FitDialogBounds(new Rect(-400 * scale, -80 * scale, 520 * scale, 480 * scale), work);
            if (!work.Contains(fitted)) throw new Exception("Dialog escaped a secondary monitor work area.");
        }
        var summary = (StackPanel)typeof(SkillInstallDialog).GetField("summary", flags)!.GetValue(dialog)!;
        var status = (TextBlock)typeof(SkillInstallDialog).GetField("status", flags)!.GetValue(dialog)!;
        var originalStatus = status.Text;
        // Simulate content arriving after the initially small dialog was centered,
        // then a long package-manager error on a short/high-DPI desktop.
        dialog.Top = SystemParameters.WorkArea.Bottom - 100;
        for (var i = 0; i < 40; i++) summary.Children.Add(new TextBlock { Text = "Verified installation destination " + i, Height = 24 });
        dialog.UpdateLayout();
        PumpLayout();
        if (dialog.Top < SystemParameters.WorkArea.Top - 1 || dialog.Top + dialog.ActualHeight > SystemParameters.WorkArea.Bottom + 1)
            throw new Exception("Async dialog growth left the window outside the desktop.");
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.Height = 340;
        status.Text = string.Join("\n", Enumerable.Repeat("A long dependency installation error requiring review.", 80));
        dialog.UpdateLayout(); PumpLayout();
        foreach (var name in new[] { "action", "close" })
        {
            var button = (Button)typeof(SkillInstallDialog).GetField(name, flags)!.GetValue(dialog)!;
            var bounds = button.TransformToAncestor(dialog).TransformBounds(new Rect(button.RenderSize));
            if (button.ActualHeight < 16 || bounds.Top < 0 || bounds.Left < 0 || bounds.Bottom > dialog.ActualHeight || bounds.Right > dialog.ActualWidth)
                throw new Exception("Install/cancel footer was clipped on a short desktop.");
        }
        if (!FindVisuals<ScrollViewer>(dialog).Any(s => s.ScrollableHeight > 0))
            throw new Exception("Long installation content did not become scrollable.");
        status.Text = originalStatus;
        dialog.UpdateLayout();
        Console.WriteLine("PASS install dialog async growth, desktop containment, fixed action footer and long-error scrolling at 340 DIP height");

        static void PumpLayout()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
    }
}
