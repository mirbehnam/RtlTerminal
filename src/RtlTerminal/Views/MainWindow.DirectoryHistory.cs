using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RtlTerminal;

public partial class MainWindow
{
    private readonly DirectoryHistoryStore _directoryHistory;
    private static string StartupSocialLine(bool instagram) => instagram ? "Instagram: @BehnamTjd" : "YouTube: @aka_techno";
    private readonly DispatcherTimer _directoryPollTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    private void InitializeDirectoryHistory()
    {
        _directoryPollTimer.Tick += async (_, _) =>
        {
            var panes = _directoryHistory.Enabled ? _tabs.SelectMany(t => t.Panes).ToArray() :
                ExplorerTargetPane() is { } active ? [active] : Array.Empty<TerminalPane>();
            await Task.WhenAll(panes.Select(PollDirectoryAsync));
        };
        _directoryPollTimer.Start();
    }

    private void ObserveDirectory(TerminalPane pane, string? path)
    {
        SetPaneDirectory(pane, path);
        if (!_directoryHistory.Enabled || DirectoryHistoryStore.Normalize(path) is not { } normalized) return;
        lock (pane.DirectoryHistoryGate)
        {
            var comparison = pane.Profile == TerminalProfile.Wsl ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (string.Equals(pane.LastHistoryDirectory, normalized, comparison)) return;
            try
            {
                if (_directoryHistory.Visit(normalized, pane.Profile.ToString(), pane.Profile == TerminalProfile.Wsl ? pane.WslDistribution : null))
                    pane.LastHistoryDirectory = normalized;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }

    private async Task PollDirectoryAsync(TerminalPane pane)
    {
        if (pane.DirectoryPollPending || pane.Session is not { } session || pane.SessionEnded) return;
        pane.DirectoryPollPending = true;
        try
        {
            var path = await Task.Run(async () => await ReadExplorerDirectoryAsync(pane));
            if (pane.Session == session && !pane.SessionEnded) ObserveDirectory(pane, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or System.ComponentModel.Win32Exception) { }
        finally { pane.DirectoryPollPending = false; }
    }

    private void OpenHistoryDirectory(DirectoryHistoryEntry entry)
        // Use the recorded shell and distribution. Do not substitute the active pane's profile.
        => OpenDirectoryAt(GetHistoryProfile(entry), entry.Path, entry.Distribution);

    private void BrowseForDirectory() => BrowseForDirectory(null);

    private void BrowseForDirectory(string? chosen)
    {
        var pane = ExplorerTargetPane();
        var path = chosen ?? FolderBrowser.Pick(this, pane is null ? null : PaneDirectory(pane));
        if (path is null) return;
        // A picked folder inherits the active pane's shell so it matches the terminal
        // in view; otherwise it follows the last chosen profile. The open-mode
        // preference still decides whether an untouched tab is reused.
        var (profile, distribution) = BrowseShell(pane);
        OpenDirectoryAt(profile, path, distribution);
    }

    private (TerminalProfile Profile, string? Distribution) BrowseShell(TerminalPane? pane)
    {
        var profile = pane?.Profile ?? _defaultProfile;
        var distribution = profile == TerminalProfile.Wsl ? pane?.WslDistribution ?? _defaultWslDistribution : null;
        return (profile, distribution);
    }

    private string? PaneDirectory(TerminalPane pane)
    {
        lock (pane.DirectoryHistoryGate) return pane.CurrentDirectory;
    }

    private void OpenDirectoryAt(TerminalProfile profile, string path, string? distribution)
        => OpenDirectoryAtCore(profile, path, distribution, AppSettings.LoadDirectoryOpenMode(),
            message => UiText.Show(this, message, "Directory history"));

    private void OpenDirectoryAtCore(TerminalProfile profile, string path, string? distribution, DirectoryOpenMode mode, Action<string> reportError)
    {
        try
        {
            if (!Directory.Exists(path)) { reportError("This directory is currently unavailable."); return; }
            var tab = _activeTab;
            var pane = ActivePane;
            var action = pane is null || tab is null ? DirectoryOpenAction.NewTab :
                DirectoryOpenPolicy.Decide(mode, tab.Panes.Any(p => p.HasUserInput));
            if (action == DirectoryOpenAction.Confirm)
            {
                var dialog = new DirectoryReplaceWindow { Owner = this };
                dialog.ShowDialog(); action = dialog.Action;
                // A dialog must not accidentally replace a different tab or pane.
                if (!ReferenceEquals(tab, _activeTab) || !ReferenceEquals(pane, ActivePane)) return;
            }
            if (action == DirectoryOpenAction.Cancel) return;
            if (action == DirectoryOpenAction.NewTab) { CreateTerminalTab(profile, path, distribution); return; }
            if (pane is null || tab is null) return;
            if (tab.Panes.Any(p => p == _macroPane) && (_macroRecorder != null || _macroCancellation != null || _macroPreparing))
            { reportError("Stop macro recording or playback before replacing this terminal."); return; }
            ReplaceDirectoryPane(tab, pane, profile, path, distribution);
        }
        catch (Exception ex) { reportError(ex.Message); }
    }

    private void ReplaceDirectoryPane(TerminalTab tab, TerminalPane pane, TerminalProfile profile,
        string path, string? distribution, bool backgroundStart = false)
    {
        StorePaneSizes();
        var replacement = CreatePane(profile);
        replacement.WslDistribution = profile == TerminalProfile.Wsl ? distribution ?? _defaultWslDistribution : null;
        tab.LayoutRoot = tab.LayoutRoot.Replace(pane, new PaneLayout(replacement));
        tab.Panes[tab.Panes.IndexOf(pane)] = replacement;
        tab.ActivePane = replacement;
        pane.IsShown = false;
        ShowTab(tab);
        _ = pane.DisposeAsync();
        StartPaneCore(replacement, path, showIntroduction: true, backgroundStart);
        replacement.View.Focus();
    }

    private static TerminalProfile GetHistoryProfile(DirectoryHistoryEntry entry) => entry.Profile switch
    {
        "Wsl" => TerminalProfile.Wsl,
        "PowerShell7" or "PowerShellCore" => TerminalProfile.PowerShell7,
        "GitBash" => TerminalProfile.GitBash,
        "PowerShell" => TerminalProfile.PowerShell,
        _ => TerminalProfile.CommandPrompt
    };

    private void ShowDirectoryHistory()
    {
        var window = new DirectoryHistoryWindow(_directoryHistory) { Owner = this };
        if (window.ShowDialog() != true) return;
        if (window.BrowsedDirectory is { } browsed) BrowseForDirectory(browsed);
        else if (window.SelectedDirectory is { } entry) OpenHistoryDirectory(entry);
    }
}
