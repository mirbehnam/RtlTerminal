using Microsoft.Win32;
using System.Windows;

namespace RtlTerminal;

public readonly record struct TerminalFontSettings(
    string Family,
    double Size,
    bool Bold,
    bool Italic);

public enum HtmlPreviewScope { CurrentPage, RecentToEnd, EntireHistory }

public static class AppSettings
{
    private const string SettingsKey = @"Software\RtlTerminal";
    private const string FontDefaultsRevisionKey = "FontDefaultsRevision";
    private const int FontDefaultsRevision = 1;
    internal const string DefaultTerminalFontFamily = "Courier New";
    internal const double DefaultTerminalFontSize = 16;
    internal static TerminalFontSettings DefaultTerminalFont => new(DefaultTerminalFontFamily, DefaultTerminalFontSize, false, false);

    public static StartupDirectoryMode LoadStartupDirectoryMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return Enum.TryParse<StartupDirectoryMode>(key?.GetValue(nameof(StartupDirectoryMode)) as string, out var mode) && Enum.IsDefined(mode)
            ? mode : StartupDirectoryMode.ChooseDirectory;
    }

    public static void SaveStartupDirectoryMode(StartupDirectoryMode mode)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue(nameof(StartupDirectoryMode), mode.ToString());
    }

    public static bool LoadDirectoryChooserOnlyAtStartup()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("DirectoryChooserOnlyAtStartup") is 1;
    }

    public static void SaveDirectoryChooserOnlyAtStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("DirectoryChooserOnlyAtStartup", enabled ? 1 : 0);
    }

    // Voice mode is on unless the user explicitly turned it off in Settings.
    internal static bool LoadVoiceMode(string registryPath = SettingsKey)
    {
        using var key = Registry.CurrentUser.OpenSubKey(registryPath);
        return key?.GetValue("VoiceModeEnabled") is not int value || value != 0;
    }

    internal static void SaveVoiceMode(bool enabled, string registryPath = SettingsKey)
    {
        using var key = Registry.CurrentUser.CreateSubKey(registryPath);
        key.SetValue("VoiceModeEnabled", enabled ? 1 : 0, RegistryValueKind.DWord);
    }

    public static bool LoadAutoHideMenu()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("AutoHideMenu") is 1;
    }

    public static bool LoadHideTabsWithMenu()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("HideTabsWithMenu") is 1;
    }

    public static void SaveAutoHideMenu(bool enabled, bool hideTabs)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("AutoHideMenu", enabled ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("HideTabsWithMenu", hideTabs ? 1 : 0, RegistryValueKind.DWord);
    }

    public static DirectoryOpenMode LoadDirectoryOpenMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return Enum.TryParse<DirectoryOpenMode>(key?.GetValue("DirectoryOpenMode") as string, out var mode) && Enum.IsDefined(mode) ? mode : DirectoryOpenMode.Smart;
    }

    public static void SaveDirectoryOpenMode(DirectoryOpenMode mode)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("DirectoryOpenMode", (Enum.IsDefined(mode) ? mode : DirectoryOpenMode.Smart).ToString());
    }

    public static TerminalBellSettings LoadBellSettings()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return TerminalBellSettings.Read(key);
    }

    internal static VoiceCaptureSettings LoadVoiceCapture()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        var defaults = VoiceCaptureSettings.Default;
        return new VoiceCaptureSettings(
            key?.GetValue("VoicePauseMilliseconds") as int? ?? defaults.PauseMilliseconds,
            key?.GetValue("VoiceThresholdDb") as int? ?? defaults.ThresholdDb).Validated();
    }

    internal static void SaveVoiceCapture(VoiceCaptureSettings settings)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("VoicePauseMilliseconds", settings.PauseMilliseconds, RegistryValueKind.DWord);
        key.SetValue("VoiceThresholdDb", settings.ThresholdDb, RegistryValueKind.DWord);
    }

    internal static string? LoadVoiceModel()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("VoiceModel") as string;
    }

    internal static void SaveVoiceModel(string model)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("VoiceModel", model);
    }

    // Unset means the selected model's first language (Persian when the model has
    // it), resolved by VoiceModels.NormalizeLanguage; "auto" stays an explicit choice.
    internal static string LoadVoiceLanguage(string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(settingsKey ?? SettingsKey);
        var value = key?.GetValue("VoiceLanguage") as string;
        return string.IsNullOrWhiteSpace(value) ? "fa" : value;
    }

    internal static void SaveVoiceLanguage(string language, string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(settingsKey ?? SettingsKey);
        key.SetValue("VoiceLanguage", string.IsNullOrWhiteSpace(language) ? "fa" : language);
    }

    internal static bool LoadVoiceInputOpened(string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(settingsKey ?? SettingsKey);
        return key?.GetValue("VoiceInputOpened") is 1;
    }

    internal static void SaveVoiceInputOpened(bool opened = true, string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(settingsKey ?? SettingsKey);
        key.SetValue("VoiceInputOpened", opened ? 1 : 0, RegistryValueKind.DWord);
    }

    internal static string LoadVoiceEngine(string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(settingsKey ?? SettingsKey);
        return (key?.GetValue("VoiceEngine") as string) switch { "segmented" => "segmented", _ => "streaming" };
    }

    internal static void SaveVoiceEngine(string engine, string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(settingsKey ?? SettingsKey);
        key.SetValue("VoiceEngine", engine == "segmented" ? "segmented" : "streaming");
    }

    // Default off: a terminal receives only finished words. On: partial
    // corrections are also typed into the terminal with Backspaces.
    internal static bool LoadVoiceTerminalReplace(string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(settingsKey ?? SettingsKey);
        return key?.GetValue("VoiceTerminalReplace") is 1;
    }

    internal static void SaveVoiceTerminalReplace(bool replace, string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(settingsKey ?? SettingsKey);
        key.SetValue("VoiceTerminalReplace", replace ? 1 : 0, RegistryValueKind.DWord);
    }

    // The last language TinyLID was sure of: the next automatic session starts there.
    internal static string? LoadTinyLidLanguage(string? settingsKey = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(settingsKey ?? SettingsKey);
        var value = key?.GetValue("TinyLidLanguage") as string;
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    internal static void SaveTinyLidLanguage(string language, string? settingsKey = null)
    {
        if (string.IsNullOrWhiteSpace(language)) return;
        using var key = Registry.CurrentUser.CreateSubKey(settingsKey ?? SettingsKey);
        key.SetValue("TinyLidLanguage", language);
    }

    public static void SaveBellSettings(TerminalBellSettings settings)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        settings.Write(key);
    }

    public static string? LoadTerminalProfile()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("TerminalProfile") as string;
    }

    public static void SaveTerminalProfile(string profile)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("TerminalProfile", profile, RegistryValueKind.String);
    }

    public static string? LoadWslDistribution()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("WslDistribution") as string;
    }

    public static void SaveWslDistribution(string? distribution)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        if (string.IsNullOrWhiteSpace(distribution)) key.DeleteValue("WslDistribution", false);
        else key.SetValue("WslDistribution", distribution, RegistryValueKind.String);
    }

    public static PaneShortcutSettings LoadPaneShortcuts()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        bool Enabled(string name) => key?.GetValue(name) is not int value || value != 0;
        return new(Enabled("PaneSplitShortcut"), Enabled("PaneNavigateShortcut"), Enabled("PaneCloseShortcut"));
    }

    public static void SavePaneShortcuts(PaneShortcutSettings settings)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("PaneSplitShortcut", settings.Split ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("PaneNavigateShortcut", settings.Navigate ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("PaneCloseShortcut", settings.Close ? 1 : 0, RegistryValueKind.DWord);
    }

    public static HtmlPreviewScope LoadPreviewScope()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return Enum.TryParse<HtmlPreviewScope>(key?.GetValue("HtmlPreviewScope") as string, out var scope) && Enum.IsDefined(scope)
            ? scope : HtmlPreviewScope.CurrentPage;
    }

    public static void SavePreviewScope(HtmlPreviewScope scope)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("HtmlPreviewScope", scope.ToString(), RegistryValueKind.String);
    }

    public static int LoadHistorySize() => LoadHistorySize(SettingsKey);

    internal static int LoadHistorySize(string registryPath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(registryPath);
        return TerminalBuffer.NormalizeMaximumScrollbackRows(
            key?.GetValue("HistorySize") is int value ? value : TerminalBuffer.DefaultMaximumScrollbackRows);
    }

    public static void SaveHistorySize(int historySize) => SaveHistorySize(historySize, SettingsKey);

    internal static void SaveHistorySize(int historySize, string registryPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(registryPath);
        key.SetValue(
            "HistorySize",
            TerminalBuffer.NormalizeMaximumScrollbackRows(historySize),
            RegistryValueKind.DWord);
    }

    public static string? LoadSkippedUpdateVersion()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("SkippedUpdateVersion") as string;
    }

    public static void SaveSkippedUpdateVersion(string? version)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);

        if (string.IsNullOrWhiteSpace(version))
            key.DeleteValue("SkippedUpdateVersion", throwOnMissingValue: false);
        else
            key.SetValue(
                "SkippedUpdateVersion",
                version,
                RegistryValueKind.String);
    }

    public static AppThemeKind LoadTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return Enum.TryParse(key?.GetValue("Theme") as string, out AppThemeKind theme)
            ? theme
            : AppThemeKind.Dark;
    }

    public static void SaveTheme(AppThemeKind theme)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("Theme", theme.ToString(), RegistryValueKind.String);
    }

    public static string? LoadColorScheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue("ColorScheme") as string;
    }

    public static void SaveColorScheme(string? name)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue("ColorScheme", name ?? "", RegistryValueKind.String);
    }

    public static TerminalFontSettings? LoadFont() => LoadFont(SettingsKey);

    internal static TerminalFontSettings LoadFont(string registryPath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(registryPath);
        if (key?.GetValue(FontDefaultsRevisionKey) is not int revision || revision < FontDefaultsRevision)
        {
            // Migrate both existing profiles and fresh installs once per Windows user.
            try { SaveFont(DefaultTerminalFont, registryPath); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException)
            { System.Diagnostics.Trace.TraceWarning("Font defaults could not be saved: {0}", ex.GetType().Name); }
            return DefaultTerminalFont;
        }

        var family = key.GetValue("FontFamily") as string;
        if (string.IsNullOrWhiteSpace(family))
            return DefaultTerminalFont;

        var size = key?.GetValue("FontSize") is string sizeText &&
            double.TryParse(
                sizeText,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedSize) && double.IsFinite(parsedSize)
            ? parsedSize
            : DefaultTerminalFontSize;

        return new TerminalFontSettings(
            family,
            Math.Clamp(size, 8, 72),
            key?.GetValue("FontBold") is int bold && bold == 1,
            key?.GetValue("FontItalic") is int italic && italic == 1);
    }

    public static void SaveFont(TerminalFontSettings settings) => SaveFont(settings, SettingsKey);

    internal static void SaveFont(TerminalFontSettings settings, string registryPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(registryPath);
        key.SetValue("FontFamily", settings.Family);
        key.SetValue(
            "FontSize",
            settings.Size.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
        key.SetValue(
            "FontBold",
            settings.Bold ? 1 : 0,
            RegistryValueKind.DWord);
        key.SetValue(
            "FontItalic",
            settings.Italic ? 1 : 0,
            RegistryValueKind.DWord);
        key.SetValue(FontDefaultsRevisionKey, FontDefaultsRevision, RegistryValueKind.DWord);
    }

}
