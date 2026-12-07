using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RtlTerminal;

public partial class MainWindow
{
    private bool _initialStartupTasksQueued;
    private bool _checkingStartupDirectory;
    private TerminalPane? _startupHomePane;

    private async Task OpenInitialDirectoryAsync()
    {
        if (_tabs.Count != 0)
        {
            QueueInitialStartupTasks();
            return;
        }

        var args = Environment.GetCommandLineArgs();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var explicitPath = StartupDirectories.ResolveLaunchDirectory(args.Length > 1 ? args[1] : null,
            Environment.CurrentDirectory, AppContext.BaseDirectory, home);
        var mode = App.PerformanceProbe ? StartupDirectoryMode.Default : AppSettings.LoadStartupDirectoryMode();
        if (explicitPath is null && mode == StartupDirectoryMode.ChooseDirectory)
        {
            StartAtDirectory(null);
            ShowStartupDirectoryPicker(home);
            return;
        }

        DirectoryHistoryEntry? lastDirectory = null;
        if (explicitPath is null && mode == StartupDirectoryMode.LastDirectory)
        {
            var recent = RecentStartupDirectories();
            try
            {
                lastDirectory = await Task.Run(() => recent.FirstOrDefault(entry => Directory.Exists(entry.Path)))
                    .WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException) { }
        }

        if (_windowClosed) return;
        if (_tabs.Count == 0)
            StartAtDirectory(lastDirectory?.Path ?? explicitPath, lastDirectory);
        QueueInitialStartupTasks();
    }

    private IReadOnlyList<DirectoryHistoryEntry> RecentStartupDirectories() =>
        _directoryHistory.Enabled ? _directoryHistory.Snapshot() : [];

    private void ShowStartupDirectoryPicker(string home)
    {
        _startupHomePane = ActivePane;
        StartupHomePath.Text = home;
        StartupHomePath.ToolTip = home;
        StartupFolderSearch.Clear();
        RefreshStartupDirectoryChoices();
        StartupDirectoryPicker.Visibility = Visibility.Visible;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (StartupDirectoryPicker.IsVisible) StartupStayButton.Focus();
        }));
    }

    private void RefreshStartupDirectoryChoices()
    {
        var home = DirectoryHistoryStore.Normalize(StartupHomePath.Text);
        StartupRecentDirectories.ItemsSource = RecentStartupDirectories()
            .Where(entry => !string.Equals(entry.Path, home, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(entry => entry.IsBookmarked)
            .Take(DirectoryHistoryStore.MenuLimit)
            .Select(entry => new StartupDirectoryChoice(entry)).ToArray();
        StartupFolderSearch_TextChanged(StartupFolderSearch, new TextChangedEventArgs(TextBox.TextChangedEvent, UndoAction.None));
    }

    private void StartupBookmark_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: StartupDirectoryChoice choice }) return;
        try { _directoryHistory.SetBookmarked(choice.Entry, !choice.Entry.IsBookmarked); RefreshStartupDirectoryChoices(); }
        catch (Exception) { UiText.Show(this, "Unable to update directory history. Please try again.", "Directory history"); }
    }

    private void StartupRemoveHistory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: StartupDirectoryChoice choice }) return;
        try { _directoryHistory.Remove(choice.Entry); RefreshStartupDirectoryChoices(); }
        catch (Exception) { UiText.Show(this, "Unable to update directory history. Please try again.", "Directory history"); }
    }

    private void StartupRecentContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu || menu.PlacementTarget is not FrameworkElement { DataContext: StartupDirectoryChoice choice }) return;
        while (menu.Items.Count > 1) menu.Items.RemoveAt(1);
        var current = choice.SelectedColor;
        menu.Items.Add(ColorPaletteMenu.Create(this, current, color =>
        {
            try
            {
                _directoryHistory.SetColor(choice.Entry, color is { } value ? $"#{value.R:X2}{value.G:X2}{value.B:X2}" : null);
                RefreshStartupDirectoryChoices();
            }
            catch (Exception) { UiText.Show(this, "Unable to update directory history. Please try again.", "Directory history"); }
        }));
    }

    private void StartupClearSearch_Click(object sender, RoutedEventArgs e)
    {
        StartupFolderSearch.Clear();
        StartupFolderSearch.Focus();
    }

    private void StartupSearchOutside_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (StartupFolderSearch.IsKeyboardFocusWithin && !StartupSearchHost.IsMouseOver)
            Keyboard.ClearFocus();
    }

    private void StartupFolderSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (StartupRecentDirectories?.ItemsSource is not { } source) return;
        var query = StartupFolderSearch.Text.Trim();
        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(source);
        view.Filter = item => item is StartupDirectoryChoice choice &&
            (choice.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             choice.Path.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private void StartAtDirectory(string? path, DirectoryHistoryEntry? entry = null, bool fromPicker = false)
    {
        var profile = entry is null ? (fromPicker ? _startupHomePane?.Profile ?? _defaultProfile : _defaultProfile) : GetHistoryProfile(entry);
        if ((profile == TerminalProfile.Wsl && !IsWslAvailable()) ||
            (profile == TerminalProfile.PowerShell7 && !IsPowerShell7Available()) ||
            (profile == TerminalProfile.GitBash && !IsGitBashAvailable()))
            profile = _defaultProfile;
        var distribution = profile == TerminalProfile.Wsl ? entry?.Distribution ?? (fromPicker ? _startupHomePane?.WslDistribution : null) : null;
        if (fromPicker && path is not null && _activeTab is { Panes.Count: 1 } tab &&
            _startupHomePane is { HasUserInput: false } homePane && ReferenceEquals(tab.ActivePane, homePane))
        {
            DismissStartupDirectoryPicker(restoreFocus: false);
            ReplaceDirectoryPane(tab, homePane, profile, path, distribution, backgroundStart: true);
            return;
        }
        CreateTerminalTabCore(profile, path, distribution, backgroundStart: true);
    }

    private void QueueInitialStartupTasks()
    {
        if (_initialStartupTasksQueued) return;
        _initialStartupTasksQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (_windowClosed) return;
            RefreshContextMenuIntegrationState();
            if (App.PerformanceProbe) return;
            PromptForContextMenuIntegration();
            _ = CheckForUpdatesOnStartupAsync();
        }));
    }

    private void DismissStartupDirectoryPicker(bool restoreFocus = true)
    {
        if (StartupDirectoryPicker.Visibility != Visibility.Visible) return;
        StartupDirectoryPicker.Visibility = Visibility.Collapsed;
        _startupHomePane = null;
        if (restoreFocus) ActiveView.Focus();
        QueueInitialStartupTasks();
    }

    private async void StartupRecentDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingStartupDirectory || sender is not Button { Tag: StartupDirectoryChoice choice }) return;
        _checkingStartupDirectory = true;
        try
        {
            StartupDirectoryStatus.Visibility = Visibility.Collapsed;
            var exists = false;
            try { exists = await Task.Run(() => Directory.Exists(choice.Path)).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (TimeoutException) { }
            if (_windowClosed || StartupDirectoryPicker.Visibility != Visibility.Visible) return;
            if (exists) StartAtDirectory(choice.Path, choice.Entry, fromPicker: true);
            else
            {
                StartupDirectoryStatus.Text = UiText.Get("This directory is currently unavailable.");
                StartupDirectoryStatus.Visibility = Visibility.Visible;
            }
        }
        finally { _checkingStartupDirectory = false; }
    }

    private void StartupHomeDirectory_Click(object sender, RoutedEventArgs e) => DismissStartupDirectoryPicker();

    private void StartupBrowseDirectory_Click(object sender, RoutedEventArgs e)
    {
        var path = FolderBrowser.Pick(this, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (path is null) return;
        if (_windowClosed || StartupDirectoryPicker.Visibility != Visibility.Visible) return;
        StartAtDirectory(path, fromPicker: true);
    }

    private void TerminalArea_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (StartupDirectoryPicker.Visibility == Visibility.Visible && !StartupDirectoryPicker.IsMouseOver)
            DismissStartupDirectoryPicker();
    }

    private void StartupDirectoryPicker_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        DismissStartupDirectoryPicker();
    }

    private sealed record StartupDirectoryChoice(DirectoryHistoryEntry Entry)
    {
        public System.Windows.Media.Color? SelectedColor
        {
            get
            {
                var value = Entry.BackgroundColor;
                if (value is not { Length: 7 } || value[0] != '#' ||
                    !uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out var rgb)) return null;
                return System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
        }
        public System.Windows.Media.Color Tint => SelectedColor is { } color
            ? System.Windows.Media.Color.FromArgb(25, color.R, color.G, color.B) : System.Windows.Media.Colors.Transparent;
        public string Path => Entry.Path;
        public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
    }
}
