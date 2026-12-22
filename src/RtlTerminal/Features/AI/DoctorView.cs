using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RtlTerminal.AI;

internal sealed class DoctorView : UserControl, IDisposable, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public UiLanguage UiLocale => UiText.Current;

    private enum StatusFilter { All, Issues, Failed, Warning, Passed, Optional }

    private sealed class CaptionConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type type, object parameter, System.Globalization.CultureInfo culture) => UiText.Get((string)parameter);
        public object ConvertBack(object value, Type type, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }

    private readonly DiagnosticService service;
    private readonly AgentManager agentManager;
    private readonly TerminalCommandHost commandHost;
    private readonly string workingDirectory;
    private readonly Func<string, SuggestedToolsView> suggestedFactory;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? activeScan;

    private readonly StackPanel resultsHost = new();
    private readonly ContentControl suggestedHost = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel diagnosticsBody = new();
    private SuggestedToolsView? suggestedView;
    private ScrollViewer? diagnosticsScroll;
    private readonly ToastPresenter toast = new();
    private readonly TextBlock passedCount = new(), warningCount = new(), issueCount = new(), suggestedCount = new();
    private readonly TextBlock statusBanner = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly ProgressBar scanProgress = new() { Height = 5, Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox searchBox = new() { MinWidth = 170, MaxWidth = 260, Padding = new Thickness(8, 4, 8, 4), FontSize = 12.5, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock searchPlaceholder = new() { Text = UiText.Get("Search..."), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 9, 0), IsHitTestVisible = false };
    private Button? categoryButton;
    private readonly Dictionary<StatusFilter, Button> filterButtons = new();
    private readonly HashSet<string> expandedResultIds = new(StringComparer.Ordinal);

    private Button? envButton;
    private Button? quickScanButton;
    private Button? deepScanButton;
    private Button? stopButton;
    private Button? reportButton;
    private Button? diagnosticsTabButton;
    private Button? suggestedTabButton;

    private string environment = "Windows";
    private StatusFilter currentFilter = StatusFilter.All;
    private DiagnosticCategory? selectedCategory;
    private string searchQuery = "";
    private DiagnosticReportSnapshot? snapshot;
    private bool isScanning;
    private bool repairBusy;
    private bool disposed;
    private int loadedOnce;
    private static Style? actionStyle;

    internal DoctorView(
        TerminalCommandHost commandHost,
        string workingDirectory,
        AgentManager? agentManager = null,
        DiagnosticService? service = null, Func<string, SuggestedToolsView>? suggestedFactory = null)
    {
        this.commandHost = commandHost;
        this.workingDirectory = workingDirectory;
        this.agentManager = agentManager ?? AgentManager.Shared;
        this.service = service ?? new DiagnosticService(this.agentManager);
        this.suggestedFactory = suggestedFactory ?? (target => new SuggestedToolsView(commandHost, workingDirectory, target,
            repairPath: item => RunRepairGuardedAsync(() => ExecuteInternalRepairAsync(item, item.SafeRemediations[0]))));

        Interlocked.Increment(ref AiActivity.Views);
        ApplyLocale();
        UiText.Changed += ApplyLocale;

        SetResourceReference(BackgroundProperty, "TerminalBackgroundBrush");
        SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        AutomationProperties.SetName(this, UiText.Get("AI Setup Doctor"));

        var root = new Grid
        {
            Margin = new Thickness(18, 14, 18, 14),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            root.RowDefinitions.Add(new RowDefinition { Height = height });
        root.Children.Add(BuildHeader());
        var summary = BuildSummaryCard(); Grid.SetRow(summary, 1); root.Children.Add(summary);
        diagnosticsTabButton = MakeButton("Diagnostics", () => { ShowSuggested(false); return Task.CompletedTask; });
        suggestedTabButton = MakeButton("Suggested tools", () => { ShowSuggested(true); return Task.CompletedTask; });
        diagnosticsTabButton.Margin = new Thickness(0, 0, 2, 0);
        suggestedTabButton.Margin = new Thickness(0);
        var navStack = new StackPanel { Orientation = Orientation.Horizontal };
        navStack.Children.Add(diagnosticsTabButton);
        navStack.Children.Add(suggestedTabButton);
        var navPill = new Border
        {
            Child = navStack,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 12)
        };
        navPill.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        navPill.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        UpdateNavigationStyles(showingSuggested: false);
        Grid.SetRow(navPill, 2); root.Children.Add(navPill);
        diagnosticsBody.Children.Add(BuildFilterToolbar()); diagnosticsBody.Children.Add(resultsHost);
        diagnosticsScroll = new ScrollViewer
        {
            Content = diagnosticsBody,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(diagnosticsScroll, 3); root.Children.Add(diagnosticsScroll);
        Grid.SetRow(suggestedHost, 3); root.Children.Add(suggestedHost);
        var surface = new Grid { ClipToBounds = true };
        surface.Children.Add(root); surface.Children.Add(toast); Content = surface;
        Loaded += OnLoaded;
        Unloaded += (_, _) => CancelScan();
        RenderResults();
    }

    internal void ShowSuggested(bool show)
    {
        if (disposed) return;
        if (show && suggestedView is null)
        {
            suggestedView = suggestedFactory(environment);
            suggestedHost.Content = suggestedView;
        }
        suggestedHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (diagnosticsScroll is not null) diagnosticsScroll.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        UpdateNavigationStyles(show);
    }

    private void UpdateNavigationStyles(bool showingSuggested)
    {
        if (diagnosticsTabButton is not null)
        {
            if (showingSuggested) diagnosticsTabButton.Background = Brushes.Transparent;
            else diagnosticsTabButton.SetResourceReference(BackgroundProperty, "MenuOpenBrush");
            diagnosticsTabButton.FontWeight = showingSuggested ? FontWeights.Normal : FontWeights.SemiBold;
        }
        if (suggestedTabButton is not null)
        {
            if (showingSuggested) suggestedTabButton.SetResourceReference(BackgroundProperty, "MenuOpenBrush");
            else suggestedTabButton.Background = Brushes.Transparent;
            suggestedTabButton.FontWeight = showingSuggested ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private UIElement BuildHeader()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = true };

        var rightControls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 2, 0, 0) };
        envButton = MakeButton("Windows", OpenEnvironmentMenuAsync, "Target environment");
        quickScanButton = MakeButton("Quick Scan", () => RunScanAsync(DiagnosticScanMode.Quick), "Run a fast offline local diagnostic scan");
        deepScanButton = MakeButton("Deep Scan", () => RunScanWithWslNoticeAsync(DiagnosticScanMode.Deep), "Run full runtime, agent, config, and official endpoint diagnostics");
        stopButton = MakeButton("Stop", () => { CancelScan(); return Task.CompletedTask; }, "Cancel the active diagnostic scan");
        stopButton.Visibility = Visibility.Collapsed;
        reportButton = MakeButton("Copy Diagnostic Report", OpenReportPreviewAsync, "Preview and copy a sanitized Markdown diagnostic report");

        rightControls.Children.Add(envButton);
        rightControls.Children.Add(quickScanButton);
        rightControls.Children.Add(deepScanButton);
        rightControls.Children.Add(stopButton);
        rightControls.Children.Add(reportButton);
        DockPanel.SetDock(rightControls, Dock.Right);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(MakeText("AI Setup Doctor", 21, bold: true));
        var subtitle = MakeText("Diagnose runtimes, PATH, WSL, proxies, configs, and AI agent readiness", 12.5);
        subtitle.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        subtitle.Margin = new Thickness(0, 3, 12, 0);
        titleStack.Children.Add(subtitle);
        header.Children.Add(rightControls);
        header.Children.Add(titleStack);
        return header;
    }

    private UIElement BuildSummaryCard()
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-5, 0, -5, 0) };
        row.Children.Add(WrapMetricAction(BuildMetricCard("Passed", passedCount, "AiInstalledBadge", "DoctorPassedBorderBrush", "M3,7 L6,10 L12,3", circle: true), "Passed", () => { ShowSuggested(false); currentFilter = StatusFilter.Passed; UpdateFilterStyles(); RenderResults(); }));
        row.Children.Add(WrapMetricAction(BuildMetricCard("Warnings", warningCount, "AiAbsentBadge", "DoctorWarningBorderBrush", "M12,2 L23,22 L1,22 Z M12,8 L12,14 M12,18 L12,19", circle: false), "Warnings", () => { ShowSuggested(false); currentFilter = StatusFilter.Warning; UpdateFilterStyles(); RenderResults(); }));
        row.Children.Add(WrapMetricAction(BuildMetricCard("Issues", issueCount, "AiFailedBadge", "DoctorIssueBorderBrush", "M3,3 L11,11 M11,3 L3,11", circle: true), "Issues", () => { ShowSuggested(false); currentFilter = StatusFilter.Failed; UpdateFilterStyles(); RenderResults(); }));
        var suggested = BuildMetricCard("Suggested", suggestedCount, "AiUpdateBadge", "DoctorSuggestedBorderBrush", "M8,18 L16,18 M9,22 L15,22 M8,15 C8,12 4,11 4,7 C4,-3 20,-3 20,7 C20,11 16,12 16,15 Z", circle: false);
        suggested.ToolTip = UiText.Get("Optional media tools for AI workflows");
        row.Children.Add(WrapMetricAction(suggested, "Suggested tools", () => ShowSuggested(true)));
        stack.Children.Add(row);
        statusBanner.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        statusBanner.Margin = new Thickness(2, 8, 2, 0);
        stack.Children.Add(statusBanner);
        scanProgress.SetResourceReference(ForegroundProperty, "AccentBrush");
        scanProgress.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        stack.Children.Add(scanProgress);
        return stack;
    }

    private Button WrapMetricAction(Border card, string accessibleName, Action onClick)
    {
        var button = new Button
        {
            Content = card,
            Cursor = Cursors.Hand,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent
        };
        button.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        button.SetResourceReference(BorderBrushProperty, "FocusBrush");
        button.Style = ActionStyle();
        AutomationProperties.SetName(button, UiText.Get(accessibleName));
        button.Click += (_, _) => onClick();
        return button;
    }

    private Border BuildMetricCard(string title, TextBlock count, string palette, string borderKey, string geometry, bool circle)
    {
        var card = new Border
        {
            Tag = "DoctorMetric:" + title,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(5, 0, 5, 0),
            MinHeight = 64
        };
        card.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        card.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconBadge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        iconBadge.SetResourceReference(BackgroundProperty, palette + "Brush");
        iconBadge.SetResourceReference(BorderBrushProperty, borderKey);

        var icon = new Grid { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (circle)
        {
            var ring = new System.Windows.Shapes.Ellipse { StrokeThickness = 1.4 };
            ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, palette + "ForegroundBrush");
            icon.Children.Add(ring);
        }
        var mark = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            StrokeThickness = 1.7,
            Stretch = Stretch.Uniform,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = circle ? 9 : 16,
            Height = circle ? 8 : 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        mark.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, palette + "ForegroundBrush");
        icon.Children.Add(mark);
        iconBadge.Child = icon;
        grid.Children.Add(iconBadge);

        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(text, 1);
        var label = MakeText(title, 12, bold: false);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(label);
        count.Text = "\u2014";
        count.FontSize = 21;
        count.FontWeight = FontWeights.SemiBold;
        count.Margin = new Thickness(0, 1, 0, 0);
        count.FlowDirection = FlowDirection.LeftToRight;
        count.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        text.Children.Add(count);
        grid.Children.Add(text);
        card.Child = grid;
        AutomationProperties.SetName(card, UiText.Get(title));
        return card;
    }

    private UIElement BuildFilterToolbar()
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = true };

        var rightSearch = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        searchBox.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        searchBox.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        searchBox.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        searchBox.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "ChromeForegroundBrush");
        searchBox.BorderThickness = new Thickness(1);
        searchBox.ToolTip = UiText.Get("Filter results by title, agent, or path");
        AutomationProperties.SetName(searchBox, UiText.Get("Search diagnostics"));
        searchPlaceholder.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        searchBox.TextChanged += (_, _) =>
        {
            searchQuery = searchBox.Text.Trim();
            searchPlaceholder.Visibility = string.IsNullOrEmpty(searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RenderResults();
        };
        var searchWrap = new Grid { Margin = new Thickness(0, 0, 6, 4), VerticalAlignment = VerticalAlignment.Center };
        searchWrap.Children.Add(searchBox);
        searchWrap.Children.Add(searchPlaceholder);
        rightSearch.Children.Add(searchWrap);

        categoryButton = MakeButton("All Categories", OpenCategoryMenuAsync, "Filter by category");
        AutomationProperties.SetName(categoryButton, UiText.Get("Filter by category"));
        rightSearch.Children.Add(categoryButton);
        DockPanel.SetDock(rightSearch, Dock.Right);
        bar.Children.Add(rightSearch);

        var pills = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (filter, label) in new[]
        {
            (StatusFilter.All, "All"),
            (StatusFilter.Issues, "Issues"),
            (StatusFilter.Failed, "Failed"),
            (StatusFilter.Warning, "Warning"),
            (StatusFilter.Passed, "Passed"),
            (StatusFilter.Optional, "Optional")
        })
        {
            var f = filter;
            var btn = MakeButton(label, () =>
            {
                currentFilter = f;
                UpdateFilterStyles();
                RenderResults();
                return Task.CompletedTask;
            });
            filterButtons[f] = btn;
            pills.Children.Add(btn);
        }
        bar.Children.Add(pills);
        UpdateFilterStyles();
        return bar;
    }

    private Task OpenCategoryMenuAsync()
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
        var allItem = new MenuItem { Header = UiText.Get("All Categories"), IsCheckable = true, IsChecked = selectedCategory is null };
        allItem.Click += (_, _) =>
        {
            selectedCategory = null;
            UpdateCategoryButtonLabel();
            RenderResults();
        };
        menu.Items.Add(allItem);
        foreach (var cat in Enum.GetValues<DiagnosticCategory>())
        {
            var c = cat;
            var item = new MenuItem { Header = UiText.Get(DiagnosticMetadata.CategoryLabel(c)), IsCheckable = true, IsChecked = selectedCategory == c };
            item.Click += (_, _) =>
            {
                selectedCategory = c;
                UpdateCategoryButtonLabel();
                RenderResults();
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = categoryButton;
        menu.IsOpen = true;
        return Task.CompletedTask;
    }

    private void UpdateCategoryButtonLabel()
    {
        if (categoryButton is null) return;
        var key = selectedCategory is { } cat ? DiagnosticMetadata.CategoryLabel(cat) : "All Categories";
        Caption(categoryButton, ContentControl.ContentProperty, key);
        categoryButton.Content = UiText.Get(key);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (disposed || Interlocked.Exchange(ref loadedOnce, 1) != 0) return;
        await Boundary(async () =>
        {
            var cached = await Task.Run(() => service.LoadCachedAsync(environment, lifetime.Token), lifetime.Token);
            if (!disposed && cached is not null)
            {
                snapshot = cached;
                RenderResults();
            }
            await RunScanAsync(DiagnosticScanMode.Quick);
        });
    }

    private async Task OpenEnvironmentMenuAsync()
    {
        var distros = await Task.Run(() => WslProfiles.Discover(), lifetime.Token);
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
        foreach (var name in new[] { "Windows" }.Concat(distros))
        {
            var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = environment == name };
            item.Click += async (_, _) => await Boundary(async () =>
            {
                CancelScan();
                environment = name;
                suggestedView?.Dispose(); suggestedView = null; suggestedHost.Content = null;
                if (suggestedHost.Visibility == Visibility.Visible) ShowSuggested(true);
                if (envButton is not null) envButton.Content = name;
                snapshot = await Task.Run(() => service.LoadCachedAsync(environment, lifetime.Token), lifetime.Token);
                RenderResults();
                await RunScanAsync(DiagnosticScanMode.Quick);
            });
            menu.Items.Add(item);
        }
        menu.PlacementTarget = envButton;
        menu.IsOpen = true;
    }

    private async Task RunScanWithWslNoticeAsync(DiagnosticScanMode mode)
    {
        if (environment != "Windows" && mode == DiagnosticScanMode.Deep)
        {
            var answer = MessageBox.Show(
                Window.GetWindow(this),
                string.Format(UiText.Get("Deep Scan will execute lightweight read-only probes inside WSL distribution '{0}', which starts it if currently stopped. Continue?"), environment),
                UiText.Get("AI Setup Doctor"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
        }
        await RunScanAsync(mode);
    }

    internal async Task RunScanAsync(DiagnosticScanMode mode)
    {
        if (repairBusy) { toast.Show(UiText.Get("Another diagnostic operation is running.")); return; }
        CancelScan();
        var local = new CancellationTokenSource();
        activeScan = local;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(local.Token, lifetime.Token);
        var ct = linked.Token;

        isScanning = true;
        UpdateScanControls(0, 1, UiText.Get(mode == DiagnosticScanMode.Quick ? "Running Quick Scan..." : "Running Deep Scan..."));
        try
        {
            var progress = new Progress<DiagnosticProgress>(p =>
            {
                if (disposed || !ReferenceEquals(activeScan, local)) return;
                UpdateScanControls(p.CompletedChecks, Math.Max(1, p.TotalChecks), p.CurrentCheckTitle);
                if (p.LatestResults.Length > 0)
                {
                    snapshot = new DiagnosticReportSnapshot(environment, mode, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false, p.LatestResults);
                    RenderResults();
                }
            });

            var result = await Task.Run(() => service.ScanAsync(environment, mode, workingDirectory, progress, ct), ct);
            if (!disposed && ReferenceEquals(activeScan, local))
            {
                snapshot = result;
                statusBanner.Text = result.Cancelled
                    ? UiText.Get("Scan cancelled. Partial results are shown below.")
                    : $"{environment} · {UiText.Get(mode == DiagnosticScanMode.Quick ? "Quick Scan complete." : "Deep Scan complete.")}";
                RenderResults();
            }
        }
        catch (OperationCanceledException)
        {
            if (!disposed && ReferenceEquals(activeScan, local))
                statusBanner.Text = UiText.Get("Scan cancelled.");
        }
        finally
        {
            if (ReferenceEquals(activeScan, local))
            {
                activeScan = null;
                isScanning = false;
                UpdateScanControls(0, 1, null);
                RenderResults();
            }
            local.Dispose();
        }
    }

    private void CancelScan()
    {
        try { activeScan?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private void UpdateScanControls(int completed, int total, string? currentCheck)
    {
        if (quickScanButton is not null) quickScanButton.IsEnabled = !isScanning;
        if (deepScanButton is not null) deepScanButton.IsEnabled = !isScanning;
        if (stopButton is not null)
        {
            stopButton.Visibility = isScanning ? Visibility.Visible : Visibility.Collapsed;
            stopButton.IsEnabled = isScanning;
        }
        if (isScanning)
        {
            scanProgress.Visibility = Visibility.Visible;
            scanProgress.Maximum = total;
            scanProgress.Value = completed;
            statusBanner.Text = string.IsNullOrEmpty(currentCheck)
                ? UiText.Get("Scanning...")
                : $"{UiText.Get("Checking")}: {UiText.Get(currentCheck)} ({completed}/{total})";
        }
        else
        {
            scanProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateFilterStyles()
    {
        foreach (var (filter, btn) in filterButtons)
        {
            btn.SetResourceReference(BackgroundProperty, filter == currentFilter ? "MenuOpenBrush" : "ToolbarBrush");
            btn.FontWeight = filter == currentFilter ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    internal void RenderResults()
    {
        if (disposed) return;
        resultsHost.Children.Clear();

        if (snapshot is null)
        {
            passedCount.Text = warningCount.Text = issueCount.Text = "\u2014";
            suggestedCount.Text = Tools.ToolRegistry.Suggested.Count().ToString();
            if (!isScanning) statusBanner.Text = UiText.Get("Run Quick Scan or Deep Scan to inspect your AI environment.");
            return;
        }

        var sum = snapshot.Summary;
        passedCount.Text = sum.Passed.ToString(); warningCount.Text = sum.Warning.ToString();
        issueCount.Text = sum.Failed.ToString(); suggestedCount.Text = Tools.ToolRegistry.Suggested.Count().ToString();
        if (!isScanning && (string.IsNullOrEmpty(statusBanner.Text) || statusBanner.Text == UiText.Get("Run Quick Scan or Deep Scan to inspect your AI environment."))) statusBanner.Text = environment + " · " + UiText.Get("Ready.");

        var filtered = snapshot.Results.Where(r => r.Category != DiagnosticCategory.SuggestedTools).Where(MatchesFilter).ToArray();
        if (filtered.Length == 0)
        {
            var empty = MakeText("No diagnostic items match the current filter.", 13);
            empty.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            empty.Margin = new Thickness(4, 12, 4, 12);
            resultsHost.Children.Add(empty);
            return;
        }

        var priorityIssues = filtered.Where(r => r.Id == "pkg.npm" && r.Status == DiagnosticStatus.Failed ||
            r.Id == "tools.git" && r.Status == DiagnosticStatus.Warning).OrderBy(DiagnosticMetadata.Priority).ToArray();
        if (priorityIssues.Length > 0)
        {
            var title = MakeText("Priority issues", 15, bold: true); title.Margin = new Thickness(2, 12, 2, 6);
            resultsHost.Children.Add(title);
            foreach (var issue in priorityIssues) resultsHost.Children.Add(BuildResultCard(issue));
        }
        var promotedIds = priorityIssues.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var group in filtered.Where(r => !promotedIds.Contains(r.Id)).OrderBy(DiagnosticMetadata.Priority).GroupBy(r => r.Category).OrderBy(g => g.Min(DiagnosticMetadata.Priority)))
        {
            var catHeader = MakeText(DiagnosticMetadata.CategoryLabel(group.Key), 15, bold: true);
            catHeader.Margin = new Thickness(2, 12, 2, 6);
            resultsHost.Children.Add(catHeader);

            if (group.Key == DiagnosticCategory.ShellEnvironment)
            {
                var rows = new StackPanel();
                foreach (var item in group) rows.Children.Add(BuildResultCard(item, compact: true));
                var shells = new Border { Tag = "DoctorShellGroup", Child = rows, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 6) };
                shells.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
                shells.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
                resultsHost.Children.Add(shells);
            }
            else foreach (var item in group)
                resultsHost.Children.Add(BuildResultCard(item));
        }
    }

    private bool MatchesFilter(DiagnosticResult r)
    {
        if (selectedCategory is { } cat && r.Category != cat) return false;
        var statusMatch = currentFilter switch
        {
            StatusFilter.Issues => r.Status is DiagnosticStatus.Failed or DiagnosticStatus.Warning,
            StatusFilter.Failed => r.Status == DiagnosticStatus.Failed,
            StatusFilter.Warning => r.Status == DiagnosticStatus.Warning,
            StatusFilter.Passed => r.Status == DiagnosticStatus.Passed,
            StatusFilter.Optional => r.Status is DiagnosticStatus.Optional or DiagnosticStatus.NotApplicable or DiagnosticStatus.NotChecked or DiagnosticStatus.Unknown,
            _ => true
        };
        if (!statusMatch) return false;
        if (string.IsNullOrEmpty(searchQuery)) return true;
        return r.Title.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) ||
               r.Summary.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) ||
               (r.AffectedComponent?.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) ?? false) ||
               (r.TargetPath?.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) ?? false) ||
               (r.Details?.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private Border BuildResultCard(DiagnosticResult item, bool compact = false)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = compact ? new Thickness(10, 5, 10, 5) : new Thickness(16, 12, 16, 12),
            Margin = compact ? new Thickness(0) : new Thickness(0, 0, 0, 8)
        };
        card.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        card.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        if (compact) card.BorderThickness = new Thickness(0);

        var body = new StackPanel();
        if (!compact && item.Status is DiagnosticStatus.Failed or DiagnosticStatus.Warning)
        {
            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var accent = new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 2, 12, 2)
            };
            accent.SetResourceReference(BackgroundProperty, item.Status == DiagnosticStatus.Failed ? "AiFailedBadgeForegroundBrush" : "AiAbsentBadgeForegroundBrush");
            layout.Children.Add(accent);
            Grid.SetColumn(body, 1);
            layout.Children.Add(body);
            card.Child = layout;
        }
        else
        {
            card.Child = body;
        }
        var topRow = new DockPanel();

        var rightChips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var (bgKey, fgKey) = BadgeResources(item.Status);
        var statusChip = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(4, 0, 0, 0) };
        statusChip.SetResourceReference(BackgroundProperty, bgKey);
        var statusTxt = new TextBlock { Text = DiagnosticMetadata.StatusIcon(item.Status) + " " + UiText.Get(DiagnosticMetadata.StatusLabel(item.Status)), FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        statusTxt.SetResourceReference(ForegroundProperty, fgKey);
        statusChip.Child = statusTxt;
        rightChips.Children.Add(statusChip);

        if (!compact && item.Importance is { } imp)
        {
            var impChip = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(4, 0, 0, 0) };
            impChip.SetResourceReference(BackgroundProperty, "ToolbarBrush");
            var impTxt = new TextBlock { Text = UiText.Get(imp.ToString()), FontSize = 11 };
            impTxt.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            impChip.Child = impTxt;
            rightChips.Children.Add(impChip);
        }

        if (!compact && item.FromCache)
        {
            var cacheChip = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(4, 0, 0, 0) };
            cacheChip.SetResourceReference(BackgroundProperty, "ToolbarBrush");
            var cacheTxt = new TextBlock { Text = UiText.Get(item.IsStale ? "Stale cache" : "Cached"), FontSize = 11 };
            cacheTxt.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            cacheChip.Child = cacheTxt;
            rightChips.Children.Add(cacheChip);
        }

        DockPanel.SetDock(rightChips, Dock.Right);
        topRow.Children.Add(rightChips);

        var titleText = new TextBlock { Text = item.Title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        if (!string.IsNullOrWhiteSpace(item.Version))
            titleText.Text += $"  ({item.Version})";
        topRow.Children.Add(titleText);
        body.Children.Add(topRow);

        var summaryBlock = new TextBlock { Text = UiText.Get(item.Summary), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 4), FontSize = 13, LineHeight = 19 };
        summaryBlock.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        if (!compact) body.Children.Add(summaryBlock);
        else titleText.ToolTip = item.Summary;

        var detailsPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (!string.IsNullOrWhiteSpace(item.AffectedComponent))
        {
            var aff = new TextBlock { Text = $"{UiText.Get("Affected")}: {item.AffectedComponent}", FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            aff.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            detailsPanel.Children.Add(aff);
        }
        if (!string.IsNullOrWhiteSpace(item.Impact))
        {
            var impBlock = new TextBlock { Text = $"{UiText.Get("Impact")}: {item.Impact}", FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            impBlock.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            detailsPanel.Children.Add(impBlock);
        }
        if (!string.IsNullOrWhiteSpace(item.TargetPath))
        {
            detailsPanel.Children.Add(CopyableText.Create(item.TargetPath, toast, entireValue: true));
        }
        if (!string.IsNullOrWhiteSpace(item.Details))
            detailsPanel.Children.Add(CopyableText.Create(item.Details, toast));

        foreach (var rem in item.SafeRemediations.Where(r => r.Kind == DiagnosticRemediationKind.ManualSteps && r.ManualSteps is { Length: > 0 }))
        {
            var stepsTitle = new TextBlock { Text = rem.Title + ":", FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 4, 0, 2) };
            detailsPanel.Children.Add(stepsTitle);
            foreach (var step in rem.ManualSteps!)
            {
                var stepTxt = new TextBlock { Text = "• " + step, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 2) };
                stepTxt.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
                detailsPanel.Children.Add(stepTxt);
            }
        }

        var actionRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        actionRow.Children.Add(MakeButton("Recheck", () => RecheckSingleAsync(item.CheckId), "Re-run this diagnostic check"));

        foreach (var rem in item.SafeRemediations)
        {
            if ((item.Id is "pkg.npm" or "tools.git" || item.Category == DiagnosticCategory.SuggestedTools) && rem.Kind == DiagnosticRemediationKind.Command) continue;
            if (rem.Kind == DiagnosticRemediationKind.EnvironmentRefresh)
                actionRow.Children.Add(MakeButton(rem.Title, () => RunRepairGuardedAsync(() => ExecuteInternalRemediationAsync(rem)), rem.Summary));
            else if (rem.Kind == DiagnosticRemediationKind.InternalRepair && rem.Apply is not null)
                actionRow.Children.Add(MakeButton(rem.Title, () => RunRepairGuardedAsync(() => ExecuteInternalRepairAsync(item, rem)), rem.Summary));
            else if (rem.Kind == DiagnosticRemediationKind.Command && rem.BuildPlan is not null)
                actionRow.Children.Add(MakeButton(rem.Title, () => RunRepairGuardedAsync(() => ExecuteCommandRemediationAsync(item, rem)), rem.Summary));
            else if (rem.Kind == DiagnosticRemediationKind.Documentation && !string.IsNullOrWhiteSpace(rem.DocsUrl))
                actionRow.Children.Add(MakeButton(rem.Title, () => { Process.Start(new ProcessStartInfo(rem.DocsUrl) { UseShellExecute = true }); return Task.CompletedTask; }, rem.Summary));
        }
        detailsPanel.Children.Add(actionRow);

        var expander = new Expander
        {
            Header = UiText.Get("Details"),
            Content = detailsPanel,
            IsExpanded = expandedResultIds.Contains(item.Id) || !compact && item.Category != DiagnosticCategory.SuggestedTools && item.Id is not ("pkg.npm" or "tools.git") && item.Status is DiagnosticStatus.Failed or DiagnosticStatus.Warning,
            Margin = new Thickness(0, 2, 0, 0)
        };
        expander.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        expander.Expanded += (_, _) => expandedResultIds.Add(item.Id);
        expander.Collapsed += (_, _) => expandedResultIds.Remove(item.Id);
        var needsAction = item.Status is DiagnosticStatus.Warning or DiagnosticStatus.Failed or DiagnosticStatus.Unknown or DiagnosticStatus.Cancelled ||
            item.Status == DiagnosticStatus.Optional;
        if (item.CheckId == "media-tools-health" && item.Status == DiagnosticStatus.Failed &&
            Tools.ToolRegistry.Find(item.Id["media-health.".Length..]) is { CanInstallOnWindows: true } mediaTool)
        {
            var repair = MakeButton("Repair FFmpeg package", async () =>
            {
                ShowSuggested(true);
                await RunRepairGuardedAsync(() => suggestedView!.RepairMediaPackageAsync(mediaTool));
                if (!disposed) await RunScanAsync(DiagnosticScanMode.Quick);
            }, "Download and verify both FFmpeg and FFprobe");
            repair.Tag = item.Id;
            rightChips.Children.Add(repair);
        }
        else if (item.CheckId == "media-tools-health" && item.Status == DiagnosticStatus.Warning)
        {
            var useVerified = MakeButton("Prefer working copy", async () =>
            {
                await RunRepairGuardedAsync(async () =>
                {
                    await Task.Run(async () =>
                    {
                        var id = item.Id["media-health.".Length..];
                        var current = await Tools.ToolDetectionService.Shared.ObserveAsync(id, "Windows", true, lifetime.Token, force: true);
                        if (!current.Verified || current.Result.Path is not { } path || Path.GetDirectoryName(path) is not { } directory)
                            throw new IOException("Could not verify this requirement");
                        DoctorPathRepair.AddAgentDirectories([(path, directory)], prepend: true);
                    }, lifetime.Token);
                });
                if (!disposed) await RunScanAsync(DiagnosticScanMode.Quick);
            }, "Move the verified copy ahead in PATH");
            rightChips.Children.Add(useVerified);
        }
        else if (needsAction)
        {
            var primary = item.SafeRemediations.FirstOrDefault(r => r.HasExecutableAction)
                ?? item.SafeRemediations.FirstOrDefault(r => r.Kind == DiagnosticRemediationKind.Documentation && r.DocsUrl is not null);
            var label = primary?.HasExecutableAction == true ? primary.Title : primary?.DocsUrl is not null ? "Official documentation" : "Details";
            var fix = MakeButton(label, async () =>
            {
                if (primary?.Kind == DiagnosticRemediationKind.Command) await RunRepairGuardedAsync(() => ExecuteCommandRemediationAsync(item, primary));
                else if (primary?.Kind == DiagnosticRemediationKind.EnvironmentRefresh) await RunRepairGuardedAsync(() => ExecuteInternalRemediationAsync(primary));
                else if (primary?.Kind == DiagnosticRemediationKind.InternalRepair) await RunRepairGuardedAsync(() => ExecuteInternalRepairAsync(item, primary));
                else if (Uri.TryCreate(primary?.DocsUrl, UriKind.Absolute, out var url) && url.Scheme == "https")
                    Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                else await ShowRepairOptionsAsync(item);
            }, primary?.Summary ?? "No automatic repair is available. Review details.");
            fix.Tag = item.Id;
            fix.MinHeight = 24; fix.Padding = new Thickness(9, 2, 9, 2); fix.Margin = new Thickness(6, 0, 0, 0);
            if (((item.Id is "pkg.npm" or "tools.git") || item.Category == DiagnosticCategory.SuggestedTools) && primary?.HasExecutableAction == true)
            {
                PrimaryActionButton.Apply(fix, pulse: item.Category != DiagnosticCategory.SuggestedTools);
                var actionLabel = item.Category == DiagnosticCategory.SuggestedTools ? "Download and install" : item.Id == "pkg.npm" ? "Install npm" : "Install Git";
                fix.SetCurrentValue(ContentControl.ContentProperty, UiText.Get(actionLabel));
                // Replace the small-label binding so language changes keep the dedicated title.
                Caption(fix, ContentControl.ContentProperty, actionLabel);
                fix.HorizontalAlignment = HorizontalAlignment.Left;
                fix.Margin = new Thickness(0, 10, 0, 6);
                body.Children.Add(fix);
            }
            else rightChips.Children.Add(fix);
            if (primary is null || primary.Kind == DiagnosticRemediationKind.Documentation)
            {
                var guide = MakeLiteralText(RepairGuidance(item), 12, margin: new Thickness(0, 4, 0, 6));
                detailsPanel.Children.Insert(0, guide);
            }
        }
        if (!compact || item.Status != DiagnosticStatus.Passed) body.Children.Add(expander);

        return card;
    }

    private async Task ExecuteInternalRepairAsync(DiagnosticResult item, DiagnosticRemediation rem)
    {
        if (rem.Apply is null) return;
        var panel = new StackPanel();
        panel.Children.Add(MakeLiteralText(UiText.Get(item.Title), 18, true));
        var summaryText = MakeLiteralText(rem.Summary, 13.5, margin: new Thickness(0, 10, 0, 6));
        summaryText.LineHeight = 20;
        panel.Children.Add(summaryText);
        if (!string.IsNullOrWhiteSpace(rem.Impact))
        {
            var impactText = MakeLiteralText(rem.Impact, 12.5, margin: new Thickness(0, 0, 0, 10));
            impactText.LineHeight = 18;
            impactText.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
            panel.Children.Add(impactText);
        }
        if (!string.IsNullOrWhiteSpace(item.Details))
        {
            var detailBox = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 4),
                Child = new ScrollViewer
                {
                    MaxHeight = 180,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = CopyableText.Create(item.Details, toast)
                }
            };
            detailBox.SetResourceReference(BackgroundProperty, "ToolbarBrush");
            detailBox.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
            panel.Children.Add(detailBox);
        }
        var dialog = RepairDialog(panel, "Fix");
        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var fixBtn = MakeButton("Fix", () => { dialog.DialogResult = true; return Task.CompletedTask; });
        PrimaryActionButton.Apply(fixBtn, pulse: false);
        fixBtn.MinHeight = 34; fixBtn.Padding = new Thickness(16, 6, 16, 6);
        var cancelBtn = MakeButton("Cancel", () => { dialog.DialogResult = false; return Task.CompletedTask; });
        cancelBtn.MinHeight = 34; cancelBtn.Padding = new Thickness(14, 6, 14, 6);
        buttons.Children.Add(fixBtn);
        buttons.Children.Add(cancelBtn);
        panel.Children.Add(buttons);
        if (dialog.ShowDialog() != true) return;
        await ExecuteInternalRemediationAsync(rem);
        toast.Show(UiText.Get("Repair finished. Review the rechecked results."));
    }

    private Window RepairDialog(StackPanel content, string title)
    {
        var owner = Window.GetWindow(this);
        var dialog = new Window { Owner = owner?.IsVisible == true ? owner : null, Title = UiText.Get(title), Width = 560,
            MaxHeight = 620, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new Border { Child = content, Padding = new Thickness(22) } };
        dialog.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        dialog.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        dialog.SourceInitialized += (_, _) => WindowCaptionTheme.Apply(dialog);
        return dialog;
    }

    private Task ShowRepairOptionsAsync(DiagnosticResult item)
    {
        var panel = new StackPanel();
        panel.Children.Add(MakeLiteralText(item.Title, 18, true));
        panel.Children.Add(MakeLiteralText(item.Summary, 13, margin: new Thickness(0, 8, 0, 8)));
        panel.Children.Add(MakeLiteralText(RepairGuidance(item), 12));
        var dialog = RepairDialog(panel, "Fix options");
        foreach (var rem in item.SafeRemediations)
        {
            if (rem.Kind == DiagnosticRemediationKind.Documentation && Uri.TryCreate(rem.DocsUrl, UriKind.Absolute, out var url) && url.Scheme == "https")
                panel.Children.Add(MakeButton(rem.Title, () => { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); return Task.CompletedTask; }, rem.Summary));
        }
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(MakeButton("Recheck", async () => { dialog.Close(); await RecheckSingleAsync(item.CheckId); }));
        buttons.Children.Add(MakeButton("Deep Scan", async () => { dialog.Close(); await RunScanWithWslNoticeAsync(DiagnosticScanMode.Deep); }));
        buttons.Children.Add(MakeButton("Close", () => { dialog.Close(); return Task.CompletedTask; }));
        panel.Children.Add(buttons); dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private static string RepairGuidance(DiagnosticResult item) => item.Category switch
    {
        DiagnosticCategory.PathEnvironment => "Review the listed paths first. Do not remove entries for disconnected drives or tools still in use. Use Windows Environment Variables to correct only confirmed obsolete entries, then Recheck.",
        DiagnosticCategory.Network => "Check the configured proxy, VPN, DNS and firewall for the listed endpoint, then Recheck or run Deep Scan. Do not disable TLS certificate validation.",
        DiagnosticCategory.Permissions => "Check read/execute permissions on the listed location. Administrator access does not repair an incorrect path or an incompatible installation. Avoid granting broad access to unrelated folders.",
        DiagnosticCategory.Configuration => "Back up the indicated configuration before editing it. Correct only the reported entries using the tool's documentation, then Recheck. Credentials and unrelated settings must be preserved.",
        DiagnosticCategory.ShellEnvironment => "Use the official installation guide below if available. For built-in Windows shells, consult Windows system-file repair guidance. Timeouts and permission errors need investigation before reinstalling.",
        DiagnosticCategory.Wsl => "Review the selected distribution using Windows WSL settings or its official setup instructions. Changes inside Linux may require its own sudo permission; Windows UAC cannot replace it.",
        _ => "Review Details and the provided installation or repair instructions, then Recheck. An unknown or timed-out result needs verification before changing configuration. No automatic repair is available for this item."
    };

    private async Task RunRepairGuardedAsync(Func<Task> action)
    {
        if (repairBusy || isScanning) { toast.Show(UiText.Get("Another diagnostic operation is running.")); return; }
        repairBusy = true;
        try { await action(); }
        finally { repairBusy = false; }
    }

    private async Task RecheckSingleAsync(string checkId)
    {
        if (repairBusy) { toast.Show(UiText.Get("Another diagnostic operation is running.")); return; }
        var updated = await Task.Run(() => service.RecheckAsync(
            environment, [checkId], snapshot?.Mode ?? DiagnosticScanMode.Quick, workingDirectory, lifetime.Token), lifetime.Token);
        MergeUpdatedResults(checkId, updated);
        statusBanner.Text = $"{UiText.Get("Rechecked")}: {checkId}";
    }

    private async Task ExecuteInternalRemediationAsync(DiagnosticRemediation rem)
    {
        var (ok, message) = await service.ApplyInternalRemediationAsync(rem, environment, lifetime.Token);
        statusBanner.Text = message;
        if (ok && rem.InvalidateCheckIds is { Length: > 0 } ids)
        {
            var updated = await Task.Run(() => service.RecheckAsync(
                environment, ids, rem.RefreshAgents ? snapshot?.Mode ?? DiagnosticScanMode.Quick : DiagnosticScanMode.Quick, workingDirectory, lifetime.Token), lifetime.Token);
            foreach (var id in ids) MergeUpdatedResults(id, updated.Where(r => r.CheckId == id).ToArray());
        }
    }

    private async Task ExecuteCommandRemediationAsync(DiagnosticResult item, DiagnosticRemediation rem)
    {
        if (rem.BuildPlan is null) return;
        var plan = await rem.BuildPlan(workingDirectory, agentManager, lifetime.Token);
        if (item.Category == DiagnosticCategory.SuggestedTools)
        {
            // The explicit Download and install action is the confirmation for
            // optional, locally registered tools; do not add a second click.
            await ExecuteConfirmedCommandAsync(item, rem, plan); return;
        }
        if (item.Id is "pkg.npm" or "tools.git" && rem.TargetEnvironment == "Windows")
        {
            if (!ConfirmQuickInstall(item.Id == "pkg.npm")) return;
            await ExecuteConfirmedCommandAsync(item, rem, plan);
            return;
        }

        var preview = new StackPanel();
        preview.Children.Add(MakeLiteralText(rem.Title, 18, bold: true));
        preview.Children.Add(MakeLiteralText($"{UiText.Get("Problem")}: {item.Title} — {item.Summary}", 13, margin: new Thickness(0, 8, 0, 4)));
        preview.Children.Add(MakeLiteralText($"{UiText.Get("Solution")}: {rem.Summary}", 13, margin: new Thickness(0, 0, 0, 4)));
        preview.Children.Add(MakeLiteralText($"{UiText.Get("Environment")}: {plan.Environment} · {plan.Method}", 12.5, margin: new Thickness(0, 0, 0, 4)));
        preview.Children.Add(MakeLiteralText($"{UiText.Get("Impact")}: {rem.Impact}", 12.5, margin: new Thickness(0, 0, 0, 6)));
        if (rem.RequiresElevation)
            preview.Children.Add(MakeLiteralText("Administrator permission is required. If this app is not elevated, Windows will request UAC after confirmation and open a separate elevated repair window. Closing the tracking tab does not cancel that elevated process.", 12));
        if (rem.RequiresElevation)
            preview.Children.Add(MakeLiteralText(UiText.Get("Note: This action may require Administrator privileges if targeting protected system directories."), 12, margin: new Thickness(0, 0, 0, 6)));

        var cmdBox = new TextBox
        {
            Text = plan.Command,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FlowDirection = FlowDirection.LeftToRight,
            FontFamily = new FontFamily("Consolas"),
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 12),
            Padding = new Thickness(8),
            BorderThickness = new Thickness(1)
        };
        cmdBox.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        cmdBox.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        cmdBox.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        preview.Children.Add(cmdBox);

        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = UiText.Get("Run Command"),
            Width = 600,
            SizeToContent = SizeToContent.Height,
            MaxHeight = 540,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Content = new Border { Child = preview, Padding = new Thickness(20) }
        };
        dialog.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        dialog.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        dialog.SourceInitialized += (_, _) => WindowCaptionTheme.Apply(dialog);

        var btns = new WrapPanel();
        btns.Children.Add(MakeButton("Run Command", () => { dialog.DialogResult = true; return Task.CompletedTask; }));
        btns.Children.Add(MakeButton("Cancel", () => { dialog.DialogResult = false; return Task.CompletedTask; }));
        preview.Children.Add(btns);

        if (dialog.ShowDialog() != true) return;

        await ExecuteConfirmedCommandAsync(item, rem, plan);
    }

    private bool ConfirmQuickInstall(bool npm)
    {
        var content = new StackPanel();
        content.Children.Add(MakeText(npm ? "Install npm" : "Install Git", 22, bold: true));
        content.Children.Add(MakeText(npm ? "Install Node.js LTS and npm on this computer." : "Install Git for Windows on this computer.", 13));
        var note = MakeText("Requires internet access. Installation progress opens in a terminal tab.", 12);
        note.SetResourceReference(ForegroundProperty, "MutedForegroundBrush"); note.Margin = new Thickness(0, 8, 0, 16); content.Children.Add(note);
        var dialog = RepairDialog(content, npm ? "Install npm" : "Install Git");
        dialog.Width = 430; dialog.ResizeMode = ResizeMode.NoResize;
        var install = MakeButton("Download and install", () => { dialog.DialogResult = true; return Task.CompletedTask; });
        PrimaryActionButton.Apply(install); install.HorizontalAlignment = HorizontalAlignment.Stretch;
        install.Margin = new Thickness(0); install.IsDefault = true;
        content.Children.Add(install);
        return dialog.ShowDialog() == true;
    }

    private async Task ExecuteConfirmedCommandAsync(DiagnosticResult item, DiagnosticRemediation rem, CommandPlan plan)
    {
        statusBanner.Text = UiText.Get("Running repair command in terminal tab...");
        var execution = DoctorRepairCommands.ForExecution(plan, rem.RequiresElevation, DoctorRepairCommands.IsAdministrator());
        var result = await commandHost(execution, lifetime.Token);
        await service.InvalidateAsync(environment, lifetime.Token);

        var recheckIds = rem.InvalidateCheckIds is { Length: > 0 } ? rem.InvalidateCheckIds : [item.CheckId];
        var updated = await Task.Run(() => service.RecheckAsync(
            environment, recheckIds, DiagnosticScanMode.Deep, workingDirectory, lifetime.Token), lifetime.Token);
        foreach (var id in recheckIds) MergeUpdatedResults(id, updated.Where(r => r.CheckId == id).ToArray());

        statusBanner.Text = result.Cancelled
            ? UiText.Get("Repair command was cancelled. Diagnostics were rechecked.")
            : result.ExitCode == 0
                ? UiText.Get("Repair command finished. Review the rechecked diagnostic results.")
                : string.Format(UiText.Get("Repair command exited with code {0}. Review the terminal tab and diagnostic status."), result.ExitCode?.ToString() ?? "?");
    }

    private Task OpenReportPreviewAsync()
    {
        var reportSnap = snapshot ?? new DiagnosticReportSnapshot(environment, DiagnosticScanMode.Quick, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false, []);
        var markdown = DoctorReportBuilder.BuildMarkdown(reportSnap, anonymize: true);

        var panel = new StackPanel();
        panel.Children.Add(MakeText("Diagnostic Report Preview", 18, bold: true));
        var note = MakeText("Usernames, personal paths, and tokens are automatically redacted before copying.", 12);
        note.SetResourceReference(ForegroundProperty, "MutedForegroundBrush");
        note.Margin = new Thickness(0, 4, 0, 8);
        panel.Children.Add(note);

        var box = new TextBox
        {
            Text = markdown,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            FlowDirection = FlowDirection.LeftToRight,
            Height = 360,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 12)
        };
        box.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        box.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        box.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        panel.Children.Add(box);

        var dialog = new Window
        {
            Owner = Window.GetWindow(this),
            Title = UiText.Get("Diagnostic Report"),
            Width = 700,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResize,
            Content = new Border { Child = panel, Padding = new Thickness(18) }
        };
        dialog.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        dialog.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        dialog.SourceInitialized += (_, _) => WindowCaptionTheme.Apply(dialog);

        var buttons = new WrapPanel();
        buttons.Children.Add(MakeButton("Copy Diagnostic Report", () =>
        {
            Clipboard.SetText(box.Text);
            statusBanner.Text = UiText.Get("Diagnostic report copied to clipboard.");
            dialog.DialogResult = true;
            return Task.CompletedTask;
        }));
        buttons.Children.Add(MakeButton("Close", () => { dialog.DialogResult = false; return Task.CompletedTask; }));
        panel.Children.Add(buttons);

        dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private void MergeUpdatedResults(string checkId, IReadOnlyList<DiagnosticResult> updated)
    {
        if (snapshot is null) return;
        var list = snapshot.Results.Where(r => r.CheckId != checkId).ToList();
        list.AddRange(updated);
        snapshot = snapshot with { CompletedAt = DateTimeOffset.UtcNow, Results = list.ToArray() };
        RenderResults();
    }

    private static (string Bg, string Fg) BadgeResources(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Passed => ("AiInstalledBadgeBrush", "AiInstalledBadgeForegroundBrush"),
        DiagnosticStatus.Warning or DiagnosticStatus.Cancelled => ("AiAbsentBadgeBrush", "AiAbsentBadgeForegroundBrush"),
        DiagnosticStatus.Failed => ("AiFailedBadgeBrush", "AiFailedBadgeForegroundBrush"),
        DiagnosticStatus.Checking => ("AiUpdateBadgeBrush", "AiUpdateBadgeForegroundBrush"),
        _ => ("ToolbarBrush", "ChromeForegroundBrush")
    };

    private Button MakeButton(string key, Func<Task> action, string? tooltipKey = null)
    {
        var btn = new Button
        {
            Content = UiText.Get(key),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 4),
            MinHeight = 30
        };
        if (tooltipKey is not null) btn.ToolTip = UiText.Get(tooltipKey);
        Caption(btn, ContentControl.ContentProperty, key);
        btn.Style = ActionStyle();
        btn.SetResourceReference(BackgroundProperty, "ToolbarBrush");
        btn.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        btn.Click += async (_, _) =>
        {
            using var busy = new ButtonBusyScope(btn);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
            await Boundary(action);
        };
        return btn;
    }

    private TextBlock MakeText(string key, double size, bool bold = false)
    {
        var block = new TextBlock { FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "ChromeForegroundBrush");
        Caption(block, TextBlock.TextProperty, key);
        return block;
    }

    private static TextBlock MakeLiteralText(string text, double size, bool bold = false, Thickness margin = default) =>
        new() { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = margin };

    private void Caption(DependencyObject target, DependencyProperty property, string key) =>
        System.Windows.Data.BindingOperations.SetBinding(target, property, new System.Windows.Data.Binding(nameof(UiLocale))
        {
            Source = this,
            Converter = new CaptionConverter(),
            ConverterParameter = key
        });

    internal static Style ActionStyle()
    {
        if (actionStyle is not null) return actionStyle;
        var surface = new FrameworkElementFactory(typeof(Border), "Surface");
        surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        surface.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        surface.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        surface.SetResourceReference(Border.BorderBrushProperty, "FocusBrush");
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(HorizontalAlignmentProperty, new TemplateBindingExtension(HorizontalContentAlignmentProperty));
        label.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        surface.AppendChild(label);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = surface };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("MenuHighlightBrush"), "Surface"));
        template.Triggers.Add(hover);
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "Surface"));
        template.Triggers.Add(focus);
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(OpacityProperty, .45, "Surface"));
        template.Triggers.Add(disabled);
        actionStyle = new Style(typeof(Button));
        actionStyle.Setters.Add(new Setter(TemplateProperty, template));
        return actionStyle;
    }

    private void ApplyLocale()
    {
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        PropertyChanged?.Invoke(this, new(nameof(UiLocale)));
        searchPlaceholder.Text = UiText.Get("Search...");
        UpdateCategoryButtonLabel();
        if (Content is not null) RenderResults();
    }

    private async Task Boundary(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Trace.TraceWarning("Doctor view: {0}", ex.GetType().Name);
            if (!disposed)
            {
                statusBanner.Text = ex is IOException or NotSupportedException or InvalidOperationException
                    ? ex.Message
                    : UiText.Get("AI Setup Doctor encountered an error. Refresh or reopen this tab.");
                toast.Show(statusBanner.Text);
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        UiText.Changed -= ApplyLocale;
        CancelScan();
        suggestedView?.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
