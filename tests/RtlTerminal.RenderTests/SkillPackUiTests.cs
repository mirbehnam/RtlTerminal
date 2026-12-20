using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RtlTerminal;
using RtlTerminal.Skills;

internal static partial class Program
{
    // Opt-in installation through the real WPF library and its terminal command host.
    private static void InstallPackInUi(string packId, bool globalScope = false, bool userInstallation = false)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var root = Directory.CreateDirectory(Path.GetFullPath("artifacts/" + packId + "-live")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(root, "ui-project")).FullName;
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
        using var cache = new SkillCatalogService(Path.Combine(root, "catalog"), channel: SkillCatalogChannel.Current);
        using var transport = new SkillHttpTransport();
        var store = userInstallation ? new SkillInstallService(transport) : new SkillInstallService(transport, Path.Combine(root, "inventory"), Path.Combine(root, "home"));
        using var controller = new SkillLibraryController(cache, userInstallation ? null : store);
        var window = new MainWindow { Width = 1040, Height = 780 };
        typeof(MainWindow).GetField("_receivingDetachedTab", flags)!.SetValue(window, true);
        var terminalHost = typeof(MainWindow).GetMethod("RunTerminalCommandAsync", flags)!.CreateDelegate<TerminalCommandHost>(window);
        TerminalCommandHost host = async (command, ct) =>
        {
            Console.WriteLine("Command: " + command.Method + " · " + command.Title);
            var result = await terminalHost(command, ct);
            Console.WriteLine($"Command result: exit={result.ExitCode}; verified={result.Verified}; {result.Error}");
            if (result.Verified != true)
            {
                var tabs = (System.Collections.IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
                foreach (var tab in tabs)
                {
                    var pane = tab!.GetType().GetProperty("ActivePane")!.GetValue(tab)!;
                    if (pane.GetType().GetProperty("Buffer")!.GetValue(pane) is TerminalBuffer buffer)
                        Console.WriteLine(string.Join("\n", buffer.CaptureSnapshot().Lines.Select(l => l.Text)));
                }
            }
            return result;
        };
        using var view = new SkillLibraryView(controller, projectDirectory: project, commandHost: host);
        typeof(MainWindow).GetMethod("OpenSkillLibrary", flags)!.Invoke(window, new object[] { (Func<SkillLibraryView>)(() => view) });
        window.Show();
        var deadline = DateTime.UtcNow.AddMinutes(7);
        void WaitFor(Func<bool> ready) => SkillsPump(() =>
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Installation timed out for {packId}.");
            // SkillsPump has a short timeout for fixture tests. It can start a fresh turn
            // here without blocking the actual dialog dispatcher.
            return ready();
        }, TimeSpan.FromMinutes(7));
        try
        {
            WaitFor(() => controller.Catalog is not null && !controller.Busy);
            FindVisuals<Button>(view).Single(b => Equals(b.Content, "Packs")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Button? video = null;
            WaitFor(() =>
            {
                window.UpdateLayout();
                video = FindVisuals<Button>(view).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "InstallPack-" + packId);
                return video?.IsEnabled == true;
            });
            video!.BringIntoView();
            video.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialogField = typeof(SkillLibraryView).GetField("activePackDialog", flags)!;
            WaitFor(() => dialogField.GetValue(view) is SkillPackInstallDialog);
            var dialog = (SkillPackInstallDialog)dialogField.GetValue(view)!;
            WaitFor(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
            if (!globalScope)
            {
                ((RadioButton)typeof(SkillPackInstallDialog).GetField("local", flags)!.GetValue(dialog)!).IsChecked = true;
                WaitFor(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan { Project: not null });
            }
            var plan = (SkillPackPlan)typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog)!;
            foreach (var tool in plan.Dependencies) Console.WriteLine($"{tool.Name}: {tool.State} ({tool.Detail})");
            var install = (Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!;
            if (install.IsEnabled)
            {
                install.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitFor(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
            }
            var library = ((System.Collections.IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!).Cast<object>()
                .Single(t => ReferenceEquals(t.GetType().GetProperty("InternalContent")!.GetValue(t), view));
            typeof(MainWindow).GetMethod("ShowTab", flags)!.Invoke(window, [library]);
            WaitFor(() => dialog.IsVisible);
            dialog.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth), (int)Math.Ceiling(dialog.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(dialog); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(root, globalScope ? "ui-global-result.png" : "ui-result.png"))) png.Save(file);
            var status = (TextBlock)typeof(SkillPackInstallDialog).GetField("status", flags)!.GetValue(dialog)!;
            Console.WriteLine(status.Text); dialog.Close();
            var verify = controller.PreviewPackAsync(packId, globalScope ? null : project, default);
            WaitFor(() => verify.IsCompleted);
            foreach (var item in verify.GetAwaiter().GetResult().Skills)
            {
                Console.WriteLine($"{item.Entry.DisplayName}: {(item.Installed ? "Installed" : "Incomplete")}");
                if (!item.Installed) Environment.ExitCode = 1;
            }
            if (globalScope && Environment.ExitCode == 0)
            {
                var inherited = controller.PreviewPackAsync(packId, project, default);
                WaitFor(() => inherited.IsCompleted);
                if (inherited.GetAwaiter().GetResult().Skills.Any(s => !s.Installed))
                    throw new Exception("Current Project did not recognize the installed Global pack.");
            }
        }
        finally { window.Hide(); window.Close(); }
    }

    private static void CheckSkillPackUi(SkillCatalog original, ResourceDictionary resources, Window owner)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var root = Directory.CreateTempSubdirectory("rtl-pack-ui-").FullName;
        var bytes = Encoding.UTF8.GetBytes("---\nname: fixture\ndescription: test\n---\nfixture\n");
        var entries = new[] {
            PackSample(original.Skills.First(e => e.Name == "frontend-design"), "frontend-design", bytes),
            PackSample(original.Skills.First(e => e.Name == "web-artifacts-builder"), "web-artifacts-builder", bytes, "runtime/node", "system-tool/ffmpeg", "system-tool/ffprobe") };
        var pack = JsonSerializer.SerializeToElement(new { id = "ui-pack", name = "Full-Stack Developer", skills = entries.Select(e => e.Id).ToArray() });
        var catalog = new SkillCatalog(original.Bundle, original.Snapshot, entries, original.Categories, [pack], original.Sources);
        var store = new SkillInstallService(new ContentTransport(bytes), Path.Combine(root, "data"), Path.Combine(root, "home"));
        using var cache = new SkillCatalogService(Path.Combine(root, "cache"), new SkillFixtureTransport(original.Bundle));
        using var controller = new SkillLibraryController(cache, store);
        typeof(SkillLibraryController).GetProperty("Catalog", flags)!.SetValue(controller, catalog);
        var project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
        var output = Directory.CreateDirectory(Path.GetFullPath("artifacts/skill-pack-screenshots")).FullName;
        SkillPackInstallDialog? dialog = null;
        void Capture(string name)
        {
            dialog!.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth), (int)Math.Ceiling(dialog.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(dialog); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
        }
        try
        {
            var installed = Task.Run(async () => { foreach (var target in store.UniversalTargets(entries[0])) await store.InstallAsync(entries[0], target, catalog.Version, default); });
            SkillsPump(() => installed.IsCompleted); installed.GetAwaiter().GetResult();
            var manualCopy = Path.Combine(store.Target("shared")!.Root, entries[1].Name);
            Directory.CreateDirectory(manualCopy);
            File.WriteAllText(Path.Combine(manualCopy, "user.txt"), "manual copy must survive");
            var fake = new PackDependenciesFake { Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            dialog = new SkillPackInstallDialog(controller, "ui-pack", "Full-Stack Developer", project, resources, fake) { Owner = owner };
            using var tabDialog = new TabOwnedDialog(FindVisuals<SkillLibraryView>(owner).Single(), dialog);
            var tabCompletion = tabDialog.ShowAsync();
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
            var global = (RadioButton)typeof(SkillPackInstallDialog).GetField("global", flags)!.GetValue(dialog)!;
            var local = (RadioButton)typeof(SkillPackInstallDialog).GetField("local", flags)!.GetValue(dialog)!;
            var action = (Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!;
            if (global.IsChecked != true || local.IsChecked == true) throw new Exception("Pack installation should default to Global.");
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan { Project: null });
            var filesOnly = FindVisuals<CheckBox>(dialog).Single(c => Equals(c.Content, "Install skill files only"));
            filesOnly.IsChecked = true;
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan { FilesOnly: true });
            filesOnly.IsChecked = false;
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan { FilesOnly: false });
            if (!FindVisuals<TextBlock>(dialog).Any(t => t.Text.Contains("✓") && t.Foreground == dialog.FindResource("AiInstalledBadgeForegroundBrush")))
                throw new Exception("Pack preview did not show a verified green installed check.");
            if (FindVisuals<CheckBox>(dialog).Any(c => !Equals(c.Content, "Install skill files only") || c.IsChecked == true))
                throw new Exception("Pack preview requires extra consent or defaults to files-only mode.");
            if (!FindVisuals<TextBlock>(dialog).Any(t => t.Text == "Existing copies will be preserved outside the skills directory before installation."))
                throw new Exception("Pack did not disclose manual-file backup before confirmation.");
            Capture("pack-global-dark");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => fake.Entered.Task.IsCompleted);
            if (action.IsEnabled || !FindVisuals<ProgressBar>(dialog).Any(p => p.IsVisible) || !owner.IsEnabled)
                throw new Exception("Pack progress or modeless terminal access regression.");
            var dragHandle = FindVisuals<Border>(dialog).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "PackDialogDragHandle");
            if (dragHandle.Cursor != System.Windows.Input.Cursors.SizeAll || dragHandle.ActualWidth < 300)
                throw new Exception("Pack drag handle does not span the header.");
            dialog.Left += 12; dialog.Top += 8; dialog.UpdateLayout();
            Capture("pack-progress-dark");
            var contentHost = (ContentControl)typeof(MainWindow).GetField("InternalTabContent", flags)!.GetValue(owner)!;
            var libraryContent = contentHost.Content;
            contentHost.Content = new TextBlock { Text = "Other active tab" };
            SkillsPump(() => !dialog.IsVisible);
            if (tabCompletion.IsCompleted || !(bool)typeof(SkillPackInstallDialog).GetField("running", flags)!.GetValue(dialog)!)
                throw new Exception("Switching tabs stopped or closed pack installation.");
            fake.Release.TrySetResult();
            SkillsPump(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
            if (dialog.IsVisible || tabCompletion.IsCompleted) throw new Exception("Hidden pack completion surfaced in another tab.");
            contentHost.Content = libraryContent;
            SkillsPump(() => dialog.IsVisible);
            var completedPlan = typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog);
            dialog.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            if (!ReferenceEquals(completedPlan, typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog)))
                throw new Exception("Restoring a dialog restarted its preview and discarded progress.");
            if (fake.Calls.Count(x => x == "ffmpeg-distribution") != 1 || !UiText.Get("Close").Equals(action.Content))
                throw new Exception("One-click pack installation did not complete.");
            Capture("pack-completed-dark"); dialog.Close();
            var retryStore = new SkillInstallService(new ContentTransport(bytes), Path.Combine(root, "retry-data"), Path.Combine(root, "retry-home"));
            using (var retryController = new SkillLibraryController(cache, retryStore))
            {
                typeof(SkillLibraryController).GetProperty("Catalog", flags)!.SetValue(retryController, catalog);
                var failing = new PackDependenciesFake { FailNode = true };
                dialog = new SkillPackInstallDialog(retryController, "ui-pack", "Retry test", project, resources, failing) { Owner = owner };
                dialog.Show(); SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
                var retry = (Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!;
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
                if (!Equals(retry.Content, "Retry") || !FindVisuals<TextBlock>(dialog).Any(t => t.Text.Contains("Node.js")))
                    throw new Exception("A failed prerequisite hid its actual reason or offered no retry.");
                failing.FailNode = false;
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
                if (!Equals(retry.Content, "Close") || !FindVisuals<TextBlock>(dialog).Any(t => t.Text.Contains("0 failed")))
                    throw new Exception("Retry did not complete remaining skills or preserve verified successes.");
                failing.Ready.Remove("ffmpeg-distribution");
                var previousPlan = typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog);
                FindVisuals<Button>(dialog).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "PackRequirementsRecheck")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan refreshed && !ReferenceEquals(refreshed, previousPlan));
                if (!retry.IsEnabled) throw new Exception("An installed pack disabled missing-tool preparation.");
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SkillsPump(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
                if (!Equals(retry.Content, "Close") || !FindVisuals<TextBlock>(dialog).Any(t => t.Text.Contains("0 failed")))
                    throw new Exception("The installed pack could not prepare its missing tools.");
                Capture("pack-retry-completed"); dialog.Close();
            }
            var saved = controller.Installed.Where(r => r.SkillId == entries[1].Id && r.PreviousContentBackup is not null).ToArray();
            if (saved.Length < 2 || saved.Select(r => r.PreviousContentBackup).Distinct().Count() != 1 ||
                File.ReadAllText(Path.Combine(saved[0].PreviousContentBackup!, "user.txt")) != "manual copy must survive")
                throw new Exception("Shared destinations duplicated or lost the preserved manual copy.");
            using (var badgeController = new SkillLibraryController(cache, store))
            {
                typeof(SkillLibraryController).GetProperty("Catalog", flags)!.SetValue(badgeController, catalog);
                var inventory = badgeController.ReadInstalledAsync(); SkillsPump(() => inventory.IsCompleted); inventory.GetAwaiter().GetResult();
                using var library = new SkillLibraryView(badgeController);
                typeof(SkillLibraryView).GetField("section", flags)!.SetValue(library, "Packs");
                void RenderPacks()
                {
                    typeof(SkillLibraryView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(library, null);
                    library.Measure(new Size(1000, 700)); library.Arrange(new Rect(0, 0, 1000, 700)); library.UpdateLayout();
                }
                RenderPacks();
                var states = (Dictionary<string, bool>)typeof(SkillLibraryView).GetField("packBadgeStates", flags)!.GetValue(library)!;
                SkillsPump(() => states.Values.Any(v => v));
                RenderPacks();
                if (!FindVisuals<TextBlock>(library).Any(t => t.Text.Contains("Installed") && t.Visibility == Visibility.Visible &&
                    t.Foreground == library.FindResource("AiInstalledBadgeForegroundBrush")))
                    throw new Exception("A verified pack badge disappeared while rechecking after render.");
                var statusKey = badgeController.PackStatusKey(pack, null);
                var diskStatus = new SkillPackStatusCache(store.PackStatusCachePath);
                var readStatus = diskStatus.LoadAsync(default); SkillsPump(() => readStatus.IsCompleted); readStatus.GetAwaiter().GetResult();
                if (!diskStatus.Installed(statusKey)) throw new Exception("Verified pack badge was not persisted.");
                var record = badgeController.Installed.First();
                var file = Path.Combine(record.Destination, "SKILL.md"); var originalBytes = File.ReadAllBytes(file);
                try
                {
                    File.WriteAllText(file, "modified fixture skill");
                    var invalid = badgeController.IsPackInstalledAsync(pack, null, force: true);
                    SkillsPump(() => invalid.IsCompleted);
                    if (invalid.GetAwaiter().GetResult()) throw new Exception("Modified pack remained verified.");
                    readStatus = diskStatus.LoadAsync(default); SkillsPump(() => readStatus.IsCompleted); readStatus.GetAwaiter().GetResult();
                    if (diskStatus.Installed(statusKey)) throw new Exception("Background verification retained stale installed status on disk.");
                }
                finally { File.WriteAllBytes(file, originalBytes); }
                Console.WriteLine("PASS installed pack badge remains visible during asynchronous rerender verification");
            }

            UiText.Select(UiLanguage.Persian, false); AppTheme.Apply(AppThemeKind.Light);
            dialog = new SkillPackInstallDialog(controller, "ui-pack", "Full-Stack Developer", project, resources, new PackDependenciesFake()) { Owner = owner };
            dialog.Show(); SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
            ((RadioButton)typeof(SkillPackInstallDialog).GetField("local", flags)!.GetValue(dialog)!).IsChecked = true;
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan { Project: not null });
            dialog.SizeToContent = SizeToContent.Manual; dialog.Height = 360; dialog.UpdateLayout();
            var primary = (Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!;
            var bounds = primary.TransformToAncestor(dialog).TransformBounds(new Rect(primary.RenderSize));
            if (dialog.FlowDirection != FlowDirection.RightToLeft || bounds.Bottom > dialog.ActualHeight || primary.ActualHeight < 16)
                throw new Exception("Pack footer clipped in narrow Persian layout.");
            Capture("pack-project-persian-light"); dialog.Close();
            UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);

            var remove = Task.Run(async () =>
            {
                foreach (var record in await store.ReadAsync(default))
                    if (record.SkillId == entries[1].Id) await store.RemoveAsync(record, default);
            });
            SkillsPump(() => remove.IsCompleted); remove.GetAwaiter().GetResult();
            var paused = new PackDependenciesFake { Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            dialog = new SkillPackInstallDialog(controller, "ui-pack", "Full-Stack Developer", project, resources, paused) { Owner = owner };
            dialog.Show(); SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
            ((Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => paused.Entered.Task.IsCompleted);
            ((Button)typeof(SkillPackInstallDialog).GetField("cancel", flags)!.GetValue(dialog)!).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => (bool)typeof(SkillPackInstallDialog).GetField("done", flags)!.GetValue(dialog)!);
            if (controller.Mutating) throw new Exception("Pack cancel left mutations locked.");
            dialog.Close();
            var closing = new PackDependenciesFake { Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            dialog = new SkillPackInstallDialog(controller, "ui-pack", "Full-Stack Developer", project, resources, closing);
            using var closingScope = new TabOwnedDialog(FindVisuals<SkillLibraryView>(owner).Single(), dialog);
            var closedTask = closingScope.ShowAsync();
            SkillsPump(() => typeof(SkillPackInstallDialog).GetField("plan", flags)!.GetValue(dialog) is SkillPackPlan);
            ((Button)typeof(SkillPackInstallDialog).GetField("install", flags)!.GetValue(dialog)!).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SkillsPump(() => closing.Entered.Task.IsCompleted);
            closingScope.Dispose();
            SkillsPump(() => closedTask.IsCompleted);
            if (dialog.IsVisible || controller.Mutating) throw new Exception("Closing the tab left a visible or running orphaned installer.");
            Console.WriteLine("PASS native pack preview, tab-scoped visibility, completion while hidden, cancellation/tab disposal, full-width drag handle, RTL/Light footer and actual captures: " + output);
        }
        finally
        {
            dialog?.Close(); UiText.Select(UiLanguage.English, false); AppTheme.Apply(AppThemeKind.Dark);
            Directory.Delete(root, true);
        }
    }
}
