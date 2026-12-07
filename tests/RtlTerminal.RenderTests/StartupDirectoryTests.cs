using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckStartupDirectories()
    {
        foreach (var mode in Enum.GetValues<StartupDirectoryMode>())
        foreach (var onlyAtStartup in new[] { false, true })
        {
            var expected = mode == StartupDirectoryMode.ChooseDirectory && !onlyAtStartup;
            if (StartupDirectories.ShowChooserForNewTab(mode, onlyAtStartup, null) != expected ||
                StartupDirectories.ShowChooserForNewTab(mode, onlyAtStartup, @"C:\Projects"))
                throw new Exception("New tabs must respect chooser mode, startup-only preference and explicit directories.");
        }
        var root = Path.Combine(Path.GetTempPath(), "rtl-startup-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(root, "Rtl Terminal");
        var child = Path.Combine(app, "ConPty");
        var sibling = Path.Combine(root, "Rtl Terminal Projects");
        var home = Path.Combine(root, "User");
        foreach (var directory in new[] { app, child, sibling, home }) Directory.CreateDirectory(directory);
        try
        {
            void Expect(string expected, string? requested, string? argument, string cwd)
            {
                var actual = StartupDirectories.Resolve(requested, argument, cwd, app, home);
                if (actual != expected) throw new Exception($"Startup directory: expected '{expected}', got '{actual}'.");
            }
            Expect(home, null, null, app);
            Expect(home, null, null, child);
            Expect(sibling, null, null, sibling);
            Expect(app, app, null, home); // Explicit folder choices must win, including the installation itself.
            Expect(sibling, null, sibling, app);
            Expect(home, Path.Combine(root, "missing"), null, app);
            Expect(home, null, null, Path.Combine(root, "missing"));
            if (StartupDirectories.ResolveLaunchDirectory(null, app, app, home) is not null ||
                StartupDirectories.ResolveLaunchDirectory(null, home, app, home) is not null ||
                StartupDirectories.ResolveLaunchDirectory(null, sibling, app, home) != sibling ||
                StartupDirectories.ResolveLaunchDirectory(home, sibling, app, home) != home)
                throw new Exception("A normal executable launch and an explicit folder launch were not distinguished.");
            CheckStartupPicker(home, child, sibling);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void CheckStartupPicker(string home, string older, string newer)
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        var registry = @"Software\RtlTerminal.Tests\StartupPicker-" + Guid.NewGuid().ToString("N");
        var history = new DirectoryHistoryStore(registry);
        history.Visit(older, "PowerShell", null);
        history.Visit(newer, "CommandPrompt", null);
        history.Visit(home, "CommandPrompt", null);
        var window = new MainWindow(history);
        try
        {
            var show = typeof(MainWindow).GetMethod("ShowStartupDirectoryPicker", BindingFlags.NonPublic | BindingFlags.Instance)!;
            show.Invoke(window, [home]);
            var panel = (FrameworkElement)window.FindName("StartupDirectoryPicker");
            var list = (ItemsControl)window.FindName("StartupRecentDirectories");
            var stay = (Button)window.FindName("StartupStayButton");
            var browse = (Button)window.FindName("StartupBrowseButton");
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(window.MinWidth, window.MinHeight));
            root.Arrange(new Rect(0, 0, window.MinWidth, window.MinHeight));
            root.UpdateLayout();
            if (panel.Visibility != Visibility.Visible || panel.HorizontalAlignment != HorizontalAlignment.Right || panel.Width != 390 ||
                list.Parent is not ScrollViewer { ActualHeight: > 20 } scroll ||
                stay.Parent is not Grid actions || !ReferenceEquals(browse.Parent, actions) ||
                browse.ActualWidth >= stay.ActualWidth || Grid.GetRow(actions) >= Grid.GetRow(scroll) || list.Items.Count != 2 ||
                (string?)list.Items[0].GetType().GetProperty("Path")!.GetValue(list.Items[0]) != newer)
                throw new Exception($"Startup chooser layout: panel={panel.Visibility}/{panel.HorizontalAlignment}, scroll={((FrameworkElement)list.Parent).ActualHeight}, cards={browse.ActualWidth}/{stay.ActualWidth}, host={stay.Parent.GetType().Name}, items={list.Items.Count}.");
            var search = (TextBox)window.FindName("StartupFolderSearch");
            search.Text = "not-a-matching-directory";
            if (list.Items.Count != 0) throw new Exception("Folder search did not filter recent entries.");
            search.Clear();
            if (list.Items.Count != 2) throw new Exception("Clearing folder search did not restore recent entries.");
            var olderEntry = history.Snapshot().Single(e => e.Path == older);
            history.SetColor(olderEntry, "#FF8800");
            history.SetBookmarked(olderEntry, true);
            history.Visit(older, "PowerShell", null);
            var reloaded = new DirectoryHistoryStore(registry);
            if (!reloaded.Snapshot().Single(e => e.Path == older).IsBookmarked)
                throw new Exception("Bookmarks must persist and survive revisiting a folder.");
            if (reloaded.Snapshot().Single(e => e.Path == older).BackgroundColor != "#FF8800")
                throw new Exception("Folder colors must persist and survive revisiting a folder.");
            history.Visit(newer, "CommandPrompt", null);
            show.Invoke(window, [home]);
            var first = list.Items[0];
            if ((string?)first.GetType().GetProperty("Path")!.GetValue(first) != older)
                throw new Exception("Bookmarked folders must stay ahead of newer visits.");
            var context = new ContextMenu { PlacementTarget = new Border { DataContext = first } };
            context.Items.Add(new MenuItem());
            typeof(MainWindow).GetMethod("StartupRecentContextMenu_Opened", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, [context, new RoutedEventArgs()]);
            var colorMenu = (MenuItem)context.Items[1];
            var colorPanel = (StackPanel)((MenuItem)colorMenu.Items[0]).Header;
            var swatches = (System.Windows.Controls.Primitives.UniformGrid)colorPanel.Children[0];
            swatches.Children.OfType<Button>().Single(b => Equals(b.ToolTip, "Cyan"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (new DirectoryHistoryStore(registry).Snapshot().Single(e => e.Path == older).BackgroundColor != "#00FFFF")
                throw new Exception("The recent-folder color flyout must update persistent history.");
            var tinted = list.Items[0].GetType().GetProperty("Tint")!.GetValue(list.Items[0]);
            if (tinted is not System.Windows.Media.Color { A: 25, G: 255, B: 255 })
                throw new Exception("Recent-folder colors must be displayed as subtle tints.");
            var remove = typeof(MainWindow).GetMethod("StartupRemoveHistory_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
            remove.Invoke(window, [new MenuItem { Tag = first }, new RoutedEventArgs()]);
            if (list.Items.Count != 1 || new DirectoryHistoryStore(registry).Snapshot().Any(e => e.Path == older))
                throw new Exception("A bookmarked folder must be removable from history.");
            first = list.Items[0];
            remove.Invoke(window, [new MenuItem { Tag = first }, new RoutedEventArgs()]);
            if (list.Items.Count != 0) throw new Exception("An unbookmarked folder must also be removable.");
            history.SetEnabled(false);
            show.Invoke(window, [home]);
            if (list.Items.Count != 0 || stay.Visibility != Visibility.Visible)
                throw new Exception("The chooser exposed disabled history or removed the Stay action.");
            var tabs = (System.Collections.IList)typeof(MainWindow).GetField("_tabs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            stay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (panel.Visibility != Visibility.Collapsed || tabs.Count != 0)
                throw new Exception("Stay did not dismiss the chooser without opening a duplicate tab.");
            show.Invoke(window, [home]);
            ((Button)window.FindName("StartupPickerCloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (panel.Visibility != Visibility.Collapsed || tabs.Count != 0)
                throw new Exception("The close button did not dismiss the chooser.");
            show.Invoke(window, [home]);
            var area = (FrameworkElement)window.FindName("TerminalArea");
            area.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });
            if (panel.Visibility != Visibility.Collapsed || tabs.Count != 0)
                throw new Exception("Clicking outside did not dismiss the chooser.");
            Console.WriteLine("PASS startup path precedence, recent order, disabled history and all chooser dismissal routes");
        }
        finally
        {
            window.Close();
            Registry.CurrentUser.DeleteSubKeyTree(registry, false);
        }
    }
}
