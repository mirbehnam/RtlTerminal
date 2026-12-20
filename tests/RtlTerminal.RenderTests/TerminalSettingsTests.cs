using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckTerminalSettings()
    {
        var registry = @"Software\RtlTerminal.Tests\FontMigration-" + Guid.NewGuid().ToString("N");
        var fresh = registry + @"\Fresh";
        var upgrade = registry + @"\Upgrade";
        var custom = new TerminalFontSettings("Consolas", 19, true, true);
        try
        {
            using (var old = Registry.CurrentUser.CreateSubKey(upgrade))
            {
                old.SetValue("FontFamily", "JetBrains Mono");
                old.SetValue("FontSize", "20");
                old.SetValue("FontBold", 1);
                old.SetValue("HistorySize", 10000);
            }
            foreach (var key in new[] { fresh, upgrade })
            {
                if (AppSettings.LoadFont(key) != new TerminalFontSettings("Courier New", 16, false, false))
                    throw new Exception("Courier New was not applied on first launch.");
                AppSettings.SaveFont(custom, key);
                if (AppSettings.LoadFont(key) != custom) throw new Exception("Font migration reset a post-upgrade preference.");
            }
            using var previous = Registry.CurrentUser.OpenSubKey(upgrade);
            if (previous?.GetValue("HistorySize") is not 10000) throw new Exception("Font migration changed the saved history.");
            AppSettings.SaveHistorySize(15000, upgrade);
            if (AppSettings.LoadHistorySize(upgrade) != 15000) throw new Exception("A custom history limit was not persisted.");
            AppSettings.SaveHistorySize(0, fresh);
            if (AppSettings.LoadHistorySize(fresh) != 0) throw new Exception("Disabling scrollback was not persisted.");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(registry, false); }

        foreach (var value in new[] { "15000", "۱۵۰۰۰", "١٥٠٠٠" })
            if (!FontSettingsWindow.TryParseHistorySize(value, out var count) || count != 15000)
                throw new Exception("Localized history size was not accepted.");
        if (FontSettingsWindow.TryParseHistorySize("50001", out _) ||
            FontSettingsWindow.TryParseHistorySize("-1", out _)) throw new Exception("Invalid history size was accepted.");
        var buffer = new TerminalBuffer(12, 3, 15000);
        buffer.Process(string.Concat(Enumerable.Repeat("line\r\n", 15100)));
        if (buffer.CaptureSnapshot().ScrollbackCount != 15000) throw new Exception("The active buffer ignored 15,000 lines.");
        if (buffer.SetMaximumScrollbackRows(2500).ScrollbackCount != 2500) throw new Exception("Reducing the live history did not trim it.");
        buffer.SetMaximumScrollbackRows(0);
        buffer.Process("one\r\ntwo\r\nthree\r\nfour\r\nfive\r\n");
        if (buffer.CaptureSnapshot().ScrollbackCount != 0) throw new Exception("Disabled scrollback still stored lines.");

        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        var window = new FontSettingsWindow("Courier New", 72, FontWeights.Normal, FontStyles.Normal, 15000);
        try
        {
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.Show();
            window.UpdateLayout();
            var history = (ComboBox)window.FindName("HistorySizeComboBox");
            if (!history.IsVisible || history.Text != "15000" || history.ActualHeight < 18)
                throw new Exception("Saved history is not visible in compact settings.");
            var tabs = (TabControl)window.FindName("SettingsTabs");
            tabs.SelectedItem = window.FindName("FontsSettingsTab");
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            window.UpdateLayout();
            var fonts = (ListBox)window.FindName("StandardFontListBox");
            if (!fonts.IsVisible || fonts.ActualHeight < 100)
                throw new Exception($"A tall preview reduced the font list to {fonts.ActualHeight} DIP (visible: {fonts.IsVisible}).");
        }
        finally { window.Close(); }
        Console.WriteLine("PASS fresh and upgraded font defaults, persisted settings, 15,000-line scrollback and compact WPF settings");
    }
}
