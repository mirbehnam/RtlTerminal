using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RtlTerminal;

public partial class FontSettingsWindow : Window
{
    private static readonly string[] RecommendedFontNames =
    [
        AppSettings.DefaultTerminalFontFamily,
        "JetBrains Mono",
        "Cascadia Mono",
        "Fira Code",
        "Iosevka",
        "Hack",
        "Geist Mono",
        "Vazir Code",
        "Cascadia Mono NF",
        "JetBrains Mono NF",
        "Cascadia Code",
        "Segoe UI Variable Text",
        "Cairo",
        "Almarai",
        "Consolas",
        "Lucida Console",
        "Source Code Pro",
        "IBM Plex Mono",
        "DejaVu Sans Mono",
        "Ubuntu Mono",
        "MesloLGS NF",
        "CaskaydiaCove Nerd Font"
    ];

    private readonly IReadOnlyList<string> _fontFamilies;
    private readonly string _initialFamily;
    private bool _synchronizingSelection;

    internal bool SelectedAutoHideMenu => AutoHideMenuCheckBox.IsChecked == true;
    internal bool SelectedVoiceMode => VoiceModeCheckBox.IsChecked == true;
    internal bool SelectedHideTabsWithMenu => HideTabsWithMenuCheckBox.IsChecked == true;

    public FontSettingsWindow(
        string family,
        double size,
        FontWeight weight,
        FontStyle style,
        int historySize,
        HtmlPreviewScope previewScope = HtmlPreviewScope.CurrentPage,
        PaneShortcutSettings? shortcuts = null)
    {
        InitializeComponent();
        VoiceModeCheckBox.IsChecked = AppSettings.LoadVoiceMode();
        AutoHideMenuCheckBox.IsChecked = AppSettings.LoadAutoHideMenu();
        HideTabsWithMenuCheckBox.IsChecked = AppSettings.LoadHideTabsWithMenu();
        InitializeBellSettings();
        InitializeMacroSettings();
        InitializeDirectoryHistorySettings();
        _fontFamilies = BundledFonts.CatalogNames.Concat(Fonts.SystemFontFamilies
            .Select(font => font.Source)
            .Select(BundledFonts.CanonicalName))
            .Where(name => !BundledFonts.IsExcluded(name))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        _initialFamily = ResolveInitialFamily(family);

        StandardFontListBox.ItemsSource = RecommendedFontNames
            .Where(IsFontAvailable)
            .ToArray();

        FontSizeComboBox.Text = size.ToString(
            CultureInfo.CurrentCulture);
        BoldCheckBox.IsChecked = weight >= FontWeights.Bold;
        ItalicCheckBox.IsChecked = style == FontStyles.Italic;
        HistorySizeComboBox.ItemsSource = new[] { 0, 2000, 5000, 10000, 15000, 25000, TerminalBuffer.MaximumScrollbackRowsLimit };
        HistorySizeComboBox.Text = historySize.ToString(CultureInfo.InvariantCulture);
        shortcuts ??= new();
        SplitShortcutCheckBox.IsChecked = shortcuts.Split;
        NavigateShortcutCheckBox.IsChecked = shortcuts.Navigate;
        CloseShortcutCheckBox.IsChecked = shortcuts.Close;
        PreviewScopeComboBox.SelectedIndex = (int)previewScope;
        RefreshFontList();
        ThemeListBox.ItemsSource = ThemeOption.All;
        ThemeListBox.SelectedItem = ThemeOption.All.First(t => t.Theme == AppTheme.Current && t.Scheme == AppTheme.Scheme);
        Closed += (_, _) => { _fontDownloadsClosed = true; foreach (var download in _fontDownloads.Values) download.Cancel(); };
    }

    public ThemeOption SelectedTheme { get; private set; } = ThemeOption.All[0];

    public void ShowThemeTab()
    {
        SettingsTabs.SelectedItem = ThemeSettingsTab;
        Loaded += (_, _) => { ThemeListBox.Focus(); ThemeListBox.ScrollIntoView(ThemeListBox.SelectedItem); };
    }

    private void ThemeListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeListBox.SelectedItem is not ThemeOption option || ThemePreviewText is null) return;
        ThemeListBox.ScrollIntoView(option);
        // Preview uses local brushes only; it never changes AppTheme or saved settings.
        ThemePreviewBorder.Background = ThemeOption.Brush(option.Background);
        ThemePreviewHeading.Text = option.Name;
        ThemePreviewHeading.Foreground = ThemeOption.Brush(option.Foreground);
        ThemePreviewTitleBar.Background = new SolidColorBrush(option.Theme == AppThemeKind.Dark ? Color.FromRgb(48,49,52) : Color.FromRgb(230,233,238));
        ThemePreviewTitle.Foreground = new SolidColorBrush(option.Theme == AppThemeKind.Dark ? Colors.White : Colors.Black);
        ThemePreviewText.Inlines.Clear();
        void Line(string text, TerminalColor color)
        {
            ThemePreviewText.Inlines.Add(new System.Windows.Documents.Run(text) { Foreground = ThemeOption.Brush(color) });
            ThemePreviewText.Inlines.Add(new System.Windows.Documents.LineBreak());
        }
        Line("PS C:\\Projects> terminal", option.Foreground);
        Line("سلام! این یک پیش‌نمایش فارسی است.", option.Foreground);
        Line("English text and numbers 123", option.Foreground);
        Line("✓ Build completed successfully", option.Ansi(2));
        Line("! Warning: check configuration", option.Ansi(3));
        Line("× Error: example message", option.Ansi(1));
        Line("https://github.com/mirbehnam/RtlTerminal", option.Ansi(4));
        ThemePreviewPalette.Children.Clear();
        for (var i = 0; i < 16; i++)
            ThemePreviewPalette.Children.Add(new Border { Width = 22, Height = 22, Margin = new Thickness(0,0,4,4), CornerRadius = new CornerRadius(3), Background = ThemeOption.Brush(option.Ansi(i)), ToolTip = $"ANSI {i}" });
    }

    public TerminalFontSettings SelectedSettings { get; private set; }
    public PaneShortcutSettings SelectedPaneShortcuts { get; private set; } = new();
    public HtmlPreviewScope SelectedPreviewScope { get; private set; }
    public int SelectedHistorySize { get; private set; } = TerminalBuffer.DefaultMaximumScrollbackRows;

    private void FontSearchTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        RefreshFontList();
    }

    private void FontPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (FontPreviewPanel is not null)
            FontPreviewPanel.Visibility = e.NewSize.Height >= 300 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshFontList()
    {
        var search = FontSearchTextBox.Text.Trim();
        var selectedFamily =
            FontListBox.SelectedItem as string ?? _initialFamily;

        FontListBox.ItemsSource = string.IsNullOrEmpty(search)
            ? _fontFamilies
            : _fontFamilies.Where(name =>
                name.Contains(
                    search,
                    StringComparison.CurrentCultureIgnoreCase));

        FontListBox.SelectedItem = selectedFamily;

        if (FontListBox.SelectedItem is null &&
            string.IsNullOrEmpty(search))
        {
            FontListBox.SelectedItem = _fontFamilies.FirstOrDefault();
        }

        FontListBox.ScrollIntoView(FontListBox.SelectedItem);
        SynchronizeStandardFontSelection(selectedFamily);
        UpdatePreview();
    }

    private void StandardFontListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_synchronizingSelection ||
            StandardFontListBox.SelectedItem is not string family)
        {
            return;
        }
        if (NeedsDownload(family)) { StandardFontListBox.SelectedItem = null; return; }

        _synchronizingSelection = true;
        FontListBox.SelectedItem = family;
        _synchronizingSelection = false;
        UpdatePreview();
    }

    private void FontListBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_synchronizingSelection)
            return;

        SynchronizeStandardFontSelection(
            FontListBox.SelectedItem as string);
        UpdatePreview();
    }

    private void FontOption_Changed(object sender, RoutedEventArgs e)
    {
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (PreviewTextBlock is null)
            return;

        var family = GetSelectedFamily();
        PreviewTextBlock.FontFamily = BundledFonts.Resolve(family);
        PreviewTextBlock.FontSize = GetFontSize();
        PreviewTextBlock.FontWeight =
            BoldCheckBox.IsChecked == true
                ? FontWeights.Bold
                : FontWeights.Normal;
        PreviewTextBlock.FontStyle =
            ItalicCheckBox.IsChecked == true
                ? FontStyles.Italic
                : FontStyles.Normal;
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateMacroSettings()) return;
        if (!TryParseHistorySize(HistorySizeComboBox.Text, out var historySize))
        {
            SettingsTabs.SelectedItem = GeneralSettingsTab;
            HistorySizeComboBox.Focus();
            UiText.Show(this, "Enter 0 to 50,000 lines. 0 disables scrollback.", "Settings",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var family = GetSelectedFamily();

        if (string.IsNullOrWhiteSpace(family))
        {
            UiText.Show(
                this,
                "Please select a font.",
                "Rtl Terminal",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        if (FontListBox.SelectedItem is string optional && NeedsDownload(optional)) { FontListBox.SelectedItem = null; return; }

        SelectedSettings = new TerminalFontSettings(
            family,
            GetFontSize(),
            BoldCheckBox.IsChecked == true,
            ItalicCheckBox.IsChecked == true);
        SelectedTheme = (ThemeOption)ThemeListBox.SelectedItem;
        SelectedHistorySize = historySize;
        SelectedPreviewScope = (HtmlPreviewScope)Math.Max(0, PreviewScopeComboBox.SelectedIndex);
        SelectedPaneShortcuts = new(SplitShortcutCheckBox.IsChecked == true, NavigateShortcutCheckBox.IsChecked == true, CloseShortcutCheckBox.IsChecked == true);
        DialogResult = true;
    }

    private double GetFontSize()
    {
        return double.TryParse(
            FontSizeComboBox.Text,
            NumberStyles.Float,
            CultureInfo.CurrentCulture,
            out var size) && double.IsFinite(size)
            ? Math.Clamp(size, 8, 72)
            : AppSettings.DefaultTerminalFontSize;
    }

    internal static bool TryParseHistorySize(string text, out int size)
    {
        var digits = new string(text.Trim().Select(c =>
        {
            var digit = CharUnicodeInfo.GetDecimalDigitValue(c);
            return digit >= 0 ? (char)('0' + digit) : c;
        }).ToArray());
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out size) &&
            size is >= 0 and <= TerminalBuffer.MaximumScrollbackRowsLimit;
    }

    private string GetSelectedFamily()
    {
        return StandardFontListBox.SelectedItem as string ??
            FontListBox.SelectedItem as string ??
            _initialFamily;
    }

    private void SynchronizeStandardFontSelection(string? family)
    {
        if (_synchronizingSelection)
            return;

        _synchronizingSelection = true;
        StandardFontListBox.SelectedItem =
            StandardFontListBox.Items
                .Cast<string>()
                .FirstOrDefault(name =>
                    string.Equals(
                        name,
                        family,
                        StringComparison.CurrentCultureIgnoreCase));
        _synchronizingSelection = false;
    }

    private bool IsFontAvailable(string fontName)
    {
        return _fontFamilies.Contains(
            fontName,
            StringComparer.CurrentCultureIgnoreCase);
    }

    private string ResolveInitialFamily(string family)
    {
        foreach (var candidate in family.Split(','))
        {
            var trimmed = candidate.Trim();

            if (IsFontAvailable(trimmed) && !NeedsDownload(trimmed))
                return _fontFamilies.First(name =>
                    string.Equals(
                        name,
                        trimmed,
                        StringComparison.CurrentCultureIgnoreCase));
        }

        return _fontFamilies.FirstOrDefault(name =>
            string.Equals(
                name,
                "Cascadia Mono",
                StringComparison.CurrentCultureIgnoreCase)) ??
            _fontFamilies.FirstOrDefault(name =>
                string.Equals(
                    name,
                    "Consolas",
                    StringComparison.CurrentCultureIgnoreCase)) ??
            _fontFamilies.First();
    }
}
