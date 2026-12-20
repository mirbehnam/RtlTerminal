using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using RtlTerminal.Tools;

namespace RtlTerminal.AI;

/// <summary>On-demand tools inventory inside Doctor. Services own detection/download/installation.</summary>
internal sealed class SuggestedToolsView : UserControl, IDisposable
{
    private readonly TerminalCommandHost host;
    private readonly string workingDirectory, environment;
    private readonly ToolDetectionService detection;
    private readonly ToolInstallationService installer;
    private readonly Func<DiagnosticResult, Task>? repairPath;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? checking;
    private readonly Dictionary<string, ToolObservation> observations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> operations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TextBlock Stage, ProgressBar Bar)> progressViews = new(StringComparer.Ordinal);
    private readonly HashSet<string> expanded = new(StringComparer.Ordinal);
    private readonly Grid root = new();
    private readonly StackPanel cards = new();
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock counts = new(), notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBlock searchHint = new() { Margin = new Thickness(9, 0, 9, 6), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly TextBox search = new() { MinWidth = 140, MaxWidth = 300, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 6, 6) };
    private readonly ComboBox categories = new() { MinWidth = 140, Margin = new Thickness(0, 0, 6, 6) };
    private readonly ComboBox states = new() { MinWidth = 140, Margin = new Thickness(0, 0, 6, 6) };
    private readonly ToastPresenter toast = new();
    private Button? checkAll, cancelChecks;
    private string? selectedCategory, selectedState;
    private bool disposed, ready, rebuilding;
    private int shown = 12;
    private static ToolDefinition[] Packages() => ToolRegistry.Suggested.GroupBy(t => t.Package.Id).Select(g => g.First()).ToArray();
    private static string PackageName(ToolDefinition tool) => tool.Package.Components.Length > 1
        ? string.Join(" + ", tool.Package.Components.Select(id => ToolRegistry.Find(id)?.Name ?? id)) : tool.Name;
    private bool PackageVerified(ToolDefinition tool) => tool.Package.Components.All(id => observations.GetValueOrDefault(id)?.Verified == true);
    internal SuggestedToolsView(TerminalCommandHost host, string workingDirectory, string environment,
        ToolDetectionService? detection = null, ToolInstallationService? installer = null,
        Func<DiagnosticResult, Task>? repairPath = null)
    {
        this.host = host; this.workingDirectory = workingDirectory; this.environment = environment;
        this.detection = detection ?? ToolDetectionService.Shared;
        this.installer = installer ?? new(this.detection);
        this.repairPath = repairPath;
        SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        UiText.Changed += Localize;
        Build();
        Loaded += async (_, _) => await Guard(LoadCachedAsync);
        Unloaded += (_, _) => checking?.Cancel();
    }
    private static TextBlock Text(string text, double size = 12, bool bold = false, bool literal = false)
    {
        var block = new TextBlock { Text = literal ? text : UiText.Get(text), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "ChromeForegroundBrush");
        return block;
    }
    private Button Button(string key, Func<Task> action, bool primary = false)
    {
        var button = new Button { Content = UiText.Get(key), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 4), MinHeight = 30, Style = DoctorView.ActionStyle() };
        button.SetResourceReference(BackgroundProperty, "ToolbarBrush"); button.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        AutomationProperties.SetName(button, UiText.Get(key));
        if (primary) { PrimaryActionButton.Apply(button); button.MinWidth = 100; button.MinHeight = 34; button.Padding = new Thickness(12, 6, 12, 6); button.FontSize = 12; }
        button.Click += async (_, _) => { using var busy = new ButtonBusyScope(button); await Guard(action); };
        return button;
    }
    private void Build()
    {
        foreach (var element in new FrameworkElement[] { root, toast, search, searchHint, categories, states, counts })
            if (element.Parent is Panel parent) parent.Children.Remove(element);
        rebuilding = true; root.Children.Clear(); root.RowDefinitions.Clear();
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) root.RowDefinitions.Add(new RowDefinition { Height = height });
        var header = new StackPanel();
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        row.Children.Add(Text("Suggested tools", 16, true));
        checkAll = Button("Check All Tools", CheckAllAsync); checkAll.IsEnabled = checking is null; checkAll.Margin = new Thickness(12, 0, 6, 4); row.Children.Add(checkAll);
        cancelChecks = Button("Stop", () => { checking?.Cancel(); return Task.CompletedTask; }); cancelChecks.Visibility = checking is null ? Visibility.Collapsed : Visibility.Visible; row.Children.Add(cancelChecks);
        header.Children.Add(row); header.Children.Add(counts); root.Children.Add(header);
        var filters = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        foreach (var combo in new[] { categories, states })
        {
            combo.MinHeight = 30;
            combo.SetResourceReference(StyleProperty, "VoiceLanguageComboBoxStyle");
            combo.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "VoiceLanguageComboBoxItemStyle");
            combo.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
            combo.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
        }
        search.SetResourceReference(BackgroundProperty, "ToolbarBrush"); search.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        search.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush"); search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "ChromeForegroundBrush");
        search.ToolTip = UiText.Get("Search tools"); AutomationProperties.SetName(search, UiText.Get("Search tools"));
        var searchGrid = new Grid(); searchGrid.Children.Add(search);
        searchHint.Text = UiText.Get("Search tools"); searchHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
        searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        search.TextChanged -= SearchChanged; search.TextChanged += SearchChanged;
        searchGrid.Children.Add(searchHint); filters.Children.Add(searchGrid);
        categories.Items.Clear(); categories.Items.Add(new ComboBoxItem { Content = UiText.Get("All Categories"), Tag = "" });
        foreach (var category in ToolRegistry.Suggested.Select(t => t.Category).Distinct()) categories.Items.Add(new ComboBoxItem { Content = UiText.Get(category), Tag = category });
        categories.SelectedItem = categories.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, selectedCategory ?? ""));
        categories.SelectionChanged -= CategoryChanged; categories.SelectionChanged += CategoryChanged;
        AutomationProperties.SetName(categories, UiText.Get("Filter by category")); filters.Children.Add(categories);
        states.Items.Clear();
        foreach (var state in new[] { "All", "Installed", "Not installed", "Not checked", "Unknown", "Installation available", "Manual installation" }) states.Items.Add(new ComboBoxItem { Content = UiText.Get(state), Tag = state });
        states.SelectedItem = states.Items.OfType<ComboBoxItem>().First(i => Equals(i.Tag, selectedState ?? "All"));
        states.SelectionChanged -= StateChanged; states.SelectionChanged += StateChanged;
        AutomationProperties.SetName(states, UiText.Get("Filter by status")); filters.Children.Add(states);
        Grid.SetRow(filters, 1); root.Children.Add(filters);
        notice.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush"); Grid.SetRow(notice, 2); root.Children.Add(notice);
        if (environment != "Windows") notice.Text = UiText.Get("WSL checks run only on request and may start the selected distribution. Automatic installation is not supported.");
        scroll.Content = cards; Grid.SetRow(scroll, 3); root.Children.Add(scroll);
        var surface = new Grid(); surface.Children.Add(root); surface.Children.Add(toast); Content = surface;
        rebuilding = false; FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        Render();
    }
    private void SearchChanged(object sender, TextChangedEventArgs e) { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!rebuilding) { shown = 12; Render(); } }
    private void CategoryChanged(object sender, SelectionChangedEventArgs e) { if (!rebuilding) { selectedCategory = (categories.SelectedItem as ComboBoxItem)?.Tag as string; shown = 12; Render(); } }
    private void StateChanged(object sender, SelectionChangedEventArgs e) { if (!rebuilding) { selectedState = (states.SelectedItem as ComboBoxItem)?.Tag as string; shown = 12; Render(); } }
    private void Localize() { if (!disposed) { /* Detach before reusing filter controls. */ scroll.Content = null; root.Children.Clear(); Build(); } }
    internal async Task LoadCachedAsync()
    {
        if (ready || disposed) return;
        var cached = await Task.Run(() => detection.CachedAsync(environment, lifetime.Token), lifetime.Token);
        if (disposed) return;
        foreach (var pair in cached) observations[pair.Key] = pair.Value;
        ready = true; Render();
    }
    internal void Render()
    {
        if (disposed) return;
        cards.Children.Clear(); progressViews.Clear();
        var all = Packages();
        var installed = all.Count(PackageVerified);
        var missing = all.Count(t => !PackageVerified(t) && t.Package.Components.Any(id => observations.GetValueOrDefault(id)?.State == ToolState.NotInstalled));
        counts.Text = UiText.Format("{0} packages · {1} installed · {2} not installed · {3} unchecked or unknown", all.Length, installed, missing, all.Length - installed - missing);
        counts.ToolTip = UiText.Format("{0} tool capabilities", ToolRegistry.Suggested.Count());
        var query = search.Text.Trim();
        var found = all.Where(t => (string.IsNullOrEmpty(selectedCategory) || t.Category == selectedCategory) &&
            (query == "" || (PackageName(t) + " " + t.Description + " " + t.Publisher + " " + UiText.Get(t.Description) + " " + UiText.Get(t.Category)).Contains(query, StringComparison.OrdinalIgnoreCase)) && MatchState(t)).ToArray();
        foreach (var tool in found.Take(shown)) cards.Children.Add(Card(tool));
        if (found.Length == 0) cards.Children.Add(Text("No tools match the current filters.", 14));
        if (found.Length > shown) cards.Children.Add(Button("Show more", () => { shown += 12; Render(); return Task.CompletedTask; }));
    }
    private bool MatchState(ToolDefinition tool)
    {
        var value = observations.GetValueOrDefault(tool.Id);
        return selectedState switch
        {
            "Installed" => PackageVerified(tool),
            "Not installed" => tool.Package.Components.Any(id => observations.GetValueOrDefault(id)?.State == ToolState.NotInstalled),
            "Not checked" => value is null || value.State == ToolState.NotChecked,
            "Unknown" => value?.State is ToolState.Unknown or ToolState.AccessDenied or ToolState.NotRunnable or ToolState.VersionUnknown,
            "Installation available" => environment == "Windows" && tool.CanInstallOnWindows,
            "Manual installation" => environment != "Windows" || !tool.CanInstallOnWindows,
            _ => true
        };
    }
    private Border Card(ToolDefinition tool)
    {
        var observation = observations.GetValueOrDefault(tool.Id);
        var state = observation?.State ?? ToolState.NotChecked;
        var complete = PackageVerified(tool);
        var partial = tool.Package.Components.Any(id => observations.GetValueOrDefault(id)?.Verified == true) &&
            tool.Package.Components.Any(id => observations.GetValueOrDefault(id)?.State is ToolState.NotInstalled or ToolState.NotRunnable or ToolState.Unknown or ToolState.AccessDenied);
        var panel = new StackPanel();
        var top = new DockPanel { LastChildFill = true };
        var status = Text((complete ? "✓ " : partial ? "! " : "○ ") + UiText.Get(partial ? "Partial installation" :
            tool.Package.Components.Length > 1 && !complete ? "Not checked" : Label(state)), literal: true);
        var badge = new Border { Child = status, Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(5), Margin = new Thickness(8, 0, 0, 0) };
        badge.SetResourceReference(BackgroundProperty, complete ? "AiInstalledBadgeBrush" : partial ? "AiAbsentBadgeBrush" : "ToolbarBrush");
        status.SetResourceReference(TextBlock.ForegroundProperty, complete ? "AiInstalledBadgeForegroundBrush" : "ChromeForegroundBrush");
        DockPanel.SetDock(badge, Dock.Right); top.Children.Add(badge);
        var glyph = new System.Windows.Shapes.Path { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), Stretch = Stretch.Uniform,
            StrokeThickness = 1.4, Data = Geometry.Parse(tool.Category switch
            {
                "Video & Multimedia" => "M1,2 H15 V14 H1 Z M6,5 L11,8 L6,11 Z",
                "Image Processing" => "M1,1 H15 V15 H1 Z M2,12 L6,7 L10,11 L13,7 L15,10 M10,4 A1,1 0 1 0 12,4 A1,1 0 1 0 10,4",
                "Documents & PDF" => "M3,1 H10 L14,5 V15 H3 Z M10,1 V5 H14 M6,8 H11 M6,11 H11",
                "Browser & Desktop Automation" => "M1,2 H15 V14 H1 Z M1,6 H15 M4,4 H5 M7,4 H8",
                "Audio & Speech" => "M7,1 A3,3 0 0 1 10,4 V8 A3,3 0 0 1 4,8 V4 A3,3 0 0 1 7,1 M1,7 V8 A6,6 0 0 0 13,8 V7 M7,14 V17",
                "Data & Analysis" => "M2,4 C2,0 14,0 14,4 C14,8 2,8 2,4 V12 C2,16 14,16 14,12 V4 M2,8 C2,12 14,12 14,8",
                _ => "M5,3 L1,8 L5,13 M11,3 L15,8 L11,13 M9,1 L7,15"
            }) };
        glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush"); DockPanel.SetDock(glyph, Dock.Left); top.Children.Add(glyph);
        var title = Text(PackageName(tool), 15, true, literal: true); title.FlowDirection = FlowDirection.LeftToRight; top.Children.Add(title); panel.Children.Add(top);
        var category = Text(tool.Category); category.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush"); category.Margin = new Thickness(0, 3, 0, 4); panel.Children.Add(category);
        panel.Children.Add(Text(tool.Description, 12.5));
        if (observation?.Result.Version is { } version && tool.Package.Components.Length == 1) category.Text += " · " + version;
        if (observation?.Cached == true) category.Text += " · " + UiText.Get(observation.Stale ? "Cached · recheck recommended" : "Cached");
        if (tool.Package.Components.Length > 1)
        {
            var components = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            foreach (var component in tool.Package.Components)
            {
                var inspected = observations.GetValueOrDefault(component);
                var caption = Text((ToolRegistry.Find(component)?.Name ?? component) + ": " + UiText.Get(Label(inspected?.State ?? ToolState.NotChecked)) +
                    (inspected?.Result.Version is { } v ? " · " + v : ""), literal: true);
                caption.Margin = new Thickness(0, 0, 16, 0); caption.FlowDirection = FlowDirection.LeftToRight; components.Children.Add(caption);
            }
            panel.Children.Add(components);
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var busy = operations.ContainsKey(tool.Package.Id);
        if (!PackageVerified(tool) && environment == "Windows" && tool.CanInstallOnWindows && state is not (ToolState.AccessDenied or ToolState.Unknown))
        {
            var broken = tool.Package.Id == "ffmpeg-distribution" && tool.Package.Components.Any(id =>
                observations.GetValueOrDefault(id)?.State == ToolState.NotRunnable);
            var install = broken ? Button("Repair FFmpeg package", () => RepairMediaPackageAsync(tool), primary: true)
                : Button("Install", () => PreviewAsync(tool), primary: true);
            install.IsEnabled = !busy; actions.Children.Add(install);
        }
        else if (!tool.CanInstallOnWindows || environment != "Windows") panel.Children.Add(Text("Manual installation"));
        var recheck = Button("Recheck", () => CheckAsync(tool)); recheck.IsEnabled = !busy; actions.Children.Add(recheck);
        if (environment == "Windows" && repairPath is not null && DoctorToolPathRepair.Needed(observation, TerminalCommandEnvironment.EffectivePath))
        {
            var fixPath = Button("Add to PATH", async () =>
            {
                await repairPath(DoctorToolPathRepair.Create(tool, observation!, detection));
                if (!disposed) await CheckAsync(tool);
            }, primary: true);
            fixPath.IsEnabled = !busy; actions.Children.Add(fixPath);
            AutomationProperties.SetAutomationId(fixPath, "ToolAddToPath-" + tool.Id);
            panel.Children.Add(Text("Installed outside PATH"));
        }
        actions.Children.Add(Button("Official documentation", () => { Process.Start(new ProcessStartInfo(tool.Website) { UseShellExecute = true }); return Task.CompletedTask; }));
        panel.Children.Add(actions);
        var details = new Expander { Header = UiText.Get("Details"), Margin = new Thickness(0, 1, 0, 0), IsExpanded = expanded.Contains(tool.Id) };
        details.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        details.Expanded += (_, _) => { expanded.Add(tool.Id); details.Content ??= Details(tool, observation); };
        details.Collapsed += (_, _) => expanded.Remove(tool.Id);
        if (details.IsExpanded) details.Content = Details(tool, observation);
        panel.Children.Add(details);
        if (busy)
        {
            var stage = Text("Preparing"); var bar = new ProgressBar { Height = 4, IsIndeterminate = true, Margin = new Thickness(0, 5, 0, 8) };
            bar.SetResourceReference(ForegroundProperty, "AccentBrush"); bar.SetResourceReference(BackgroundProperty, "ToolbarBrush"); panel.Children.Add(stage); panel.Children.Add(bar);
            foreach (var component in tool.Package.Components) progressViews[component] = (stage, bar);
            var cancel = Button("Cancel", () => { operations.GetValueOrDefault(tool.Package.Id)?.Cancel(); return Task.CompletedTask; }); cancel.HorizontalAlignment = HorizontalAlignment.Left; panel.Children.Add(cancel);
        }
        var card = new Border { Tag = "Tool:" + tool.Id, Child = panel, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 0, 0, 5), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
        card.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush"); card.SetResourceReference(BorderBrushProperty, "MenuBorderBrush"); return card;
    }
    private StackPanel Details(ToolDefinition tool, ToolObservation? observation)
    {
        var content = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var component in tool.Package.Components.Where(id => id != tool.Id))
            if (observations.TryGetValue(component, out var companion))
            {
                content.Children.Add(Text((ToolRegistry.Find(component)?.Name ?? component) + ": " + UiText.Get(Label(companion.State)), literal: true));
                foreach (var path in companion.Result.AllPaths) content.Children.Add(CopyableText.Create(path, toast, entireValue: true));
                if (companion.Result.Error is not null) content.Children.Add(Text(companion.Result.Error));
            }
        content.Children.Add(Text(tool.Publisher + " · " + tool.License, literal: true));
        content.Children.Add(Text(UiText.Get("Environment") + ": " + environment + " · " + UiText.Get("Installation provenance") + ": " + UiText.Get("Unknown"), literal: true));
        if (observation is not null)
        {
            content.Children.Add(Text(UiText.Get("Last checked") + ": " + observation.CheckedAt.ToLocalTime().ToString("g"), literal: true));
            foreach (var path in observation.Result.AllPaths) content.Children.Add(CopyableText.Create(path, toast, entireValue: true));
            if (observation.Result.Error is not null) content.Children.Add(Text(DoctorPrivacy.Sanitize(observation.Result.Error), literal: true));
        }
        content.Children.Add(Text(UiText.Get("Installation method") + ": " + (tool.CanInstallOnWindows ? tool.Package.Method.ToString() : UiText.Get("Manual installation")), literal: true));
        content.Children.Add(Text(UiText.Get("Prerequisites") + ": " + (tool.Package.Prerequisites.Length == 0 ? UiText.Get("None") : string.Join(", ", tool.Package.Prerequisites)), literal: true));
        if (tool.MinimumNodeVersion is not null) content.Children.Add(Text(UiText.Format("This tool requires Node.js {0} or newer.", tool.MinimumNodeVersion), literal: true));
        if (tool.Notes.Length > 0) content.Children.Add(Text(tool.Notes));
        content.Children.Add(Text(UiText.Get("Package components") + ": " + string.Join(", ", tool.Package.Components), literal: true));
        foreach (var url in new[] { tool.Website, tool.Repository, tool.Evidence }.Distinct()) content.Children.Add(CopyableText.Create(url, toast, entireValue: true));
        content.Children.Add(Text(UiText.Get("Source verified") + ": " + tool.VerifiedOn, literal: true));
        if (tool.DependencyIds.Length > 0) content.Children.Add(Text(UiText.Get("Skill dependency identifiers") + ": " + string.Join(", ", tool.DependencyIds), literal: true));
        return content;
    }
    private async Task CheckAsync(ToolDefinition tool)
    {
        notice.Text = UiText.Get("Checking...") + " " + tool.Name;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            foreach (var component in tool.Package.Components)
            {
                var result = await Task.Run(() => detection.ObserveAsync(component, environment, true, deadline.Token, force: true), deadline.Token);
                if (disposed) return; observations[component] = result;
            }
            notice.Text = UiText.Get("Ready."); Render();
        }
        catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
        {
            if (!disposed) { notice.Text = UiText.Get("Tool verification timed out. Recheck the tool to confirm its current status."); Render(); }
        }
    }
    private async Task CheckAllAsync()
    {
        if (checking is not null) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); checking = cancel;
        checkAll!.IsEnabled = false; cancelChecks!.Visibility = Visibility.Visible;
        try
        {
            var tools = ToolRegistry.Suggested.ToArray(); var completed = 0;
            await Parallel.ForEachAsync(tools, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancel.Token }, async (tool, token) =>
            {
                try
                {
                    var observed = await detection.ObserveAsync(tool.Id, environment, true, token, force: true).ConfigureAwait(false);
                    await Dispatcher.InvokeAsync(() => { if (!disposed) { observations[tool.Id] = observed; notice.Text = UiText.Format("Checked {0} of {1} tools", ++completed, tools.Length); Render(); } });
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Trace.TraceWarning("Tool {0}: {1}", tool.Id, ex.GetType().Name); }
            });
        }
        finally { checking = null; if (!disposed) { checkAll!.IsEnabled = true; cancelChecks!.Visibility = Visibility.Collapsed; } }
    }
    internal async Task RepairMediaPackageAsync(ToolDefinition tool)
    {
        if (operations.ContainsKey(tool.Package.Id)) return;
        var plan = await Task.Run(() => installer.PlanAsync(tool, environment, workingDirectory, lifetime.Token, preferPortable: true), lifetime.Token);
        if (!disposed) await InstallAsync(plan);
    }

    private async Task PreviewAsync(ToolDefinition tool, bool portable = false)
    {
        notice.Text = UiText.Get("Checking prerequisites");
        ToolInstallationPlan? plan = null;
        try { plan = await Task.Run(() => installer.PlanAsync(tool, environment, workingDirectory, lifetime.Token, portable), lifetime.Token); }
        finally
        {
            if (!disposed)
            {
                var cached = await Task.Run(() => detection.CachedAsync(environment, lifetime.Token), lifetime.Token);
                if (!disposed) { foreach (var pair in cached) observations[pair.Key] = pair.Value; Render(); }
            }
        }
        if (!disposed && plan is not null) ShowPreview(plan);
    }
    internal void ShowPreview(ToolInstallationPlan plan)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Tag = "ToolInstallationPreview" };
        panel.Children.Add(Text(UiText.Get("Install") + " " + PackageName(plan.Tool), 20, true, literal: true));
        foreach (var (label, value) in new[] { ("Installation method", plan.Method), ("Environment", plan.Environment), ("Installation scope", plan.Scope),
            ("Destination", plan.Destination ?? UiText.Get("Managed by package installer")), ("Prerequisites", string.Join(", ", plan.Tool.Package.Prerequisites)),
            ("Package components", string.Join(", ", plan.Tool.Package.Components)), ("License", plan.Tool.License) })
            panel.Children.Add(Text(UiText.Get(label) + ": " + value, literal: true));
        panel.Children.Add(CopyableText.Create(plan.Source, toast, entireValue: true));
        panel.Children.Add(Text("The package installer may request administrator permission and download declared package dependencies. Existing terminal sessions are not restarted."));
        if (plan.Tool.Notes.Length > 0) panel.Children.Add(Text(plan.Tool.Notes));
        var command = new TextBox { Text = plan.Preview, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight,
            Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 10), MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        command.SetResourceReference(BackgroundProperty, "ToolbarBrush"); command.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); command.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush"); panel.Children.Add(command);
        if (plan.Tool.Package.Id == "ffmpeg-distribution" && !plan.Portable)
            panel.Children.Add(Button("Use verified portable download", () => PreviewAsync(plan.Tool, true)));
        var actions = new WrapPanel();
        actions.Children.Add(Button("Download and install", () => InstallAsync(plan), true));
        actions.Children.Add(Button("Cancel", () => { scroll.Content = cards; notice.Text = ""; Render(); return Task.CompletedTask; }));
        panel.Children.Add(actions); scroll.Content = panel;
    }
    internal async Task InstallAsync(ToolInstallationPlan plan)
    {
        if (operations.ContainsKey(plan.Tool.Package.Id)) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operations[plan.Tool.Package.Id] = cancel; scroll.Content = cards; Render();
        try
        {
            var progress = new Progress<ToolOperationProgress>(p => UpdateProgress(plan.Tool.Package, p));
            var result = await installer.InstallAsync(plan, host, progress, cancel.Token);
            if (disposed) return;
            foreach (var component in result.Components) observations[component.Result.ToolId] = component;
            notice.Text = UiText.Get(result.Message);
        }
        finally
        {
            operations.Remove(plan.Tool.Package.Id);
            if (!disposed)
            {
                var cached = await Task.Run(() => detection.CachedAsync(environment, lifetime.Token), lifetime.Token);
                if (!disposed) { foreach (var pair in cached) observations[pair.Key] = pair.Value; Render(); }
            }
        }
    }
    private void UpdateProgress(ToolPackage package, ToolOperationProgress progress)
    {
        if (disposed) return;
        foreach (var component in package.Components)
        {
            if (!progressViews.TryGetValue(component, out var visual)) continue;
            var download = progress.Download;
            visual.Stage.Text = UiText.Get(progress.Stage);
            if (download is not null)
            {
                visual.Stage.Text += " · " + (download.Bytes / 1048576.0).ToString("F1") + " MiB" +
                    (download.Total is { } total ? " / " + (total / 1048576.0).ToString("F1") + " MiB" : "") +
                    (download.BytesPerSecond > 0 ? " · " + (download.BytesPerSecond / 1048576.0).ToString("F1") + " MiB/s" : "") +
                    (download.Remaining is { } remaining ? " · " + remaining.ToString(@"mm\:ss") : "");
                visual.Bar.IsIndeterminate = download.Percentage is null;
                if (download.Percentage is { } percent) visual.Bar.Value = percent;
            }
        }
    }
    private static string Label(ToolState state) => state switch
    {
        ToolState.Installed => "Installed", ToolState.NotInstalled => "Not installed", ToolState.VersionUnknown => "Installed · version unknown",
        ToolState.AccessDenied => "Access denied", ToolState.Unknown => "Unknown", ToolState.NotRunnable => "Installed but not runnable",
        ToolState.Unsupported => "Unsupported environment", _ => "Not checked"
    };
    private async Task Guard(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { if (!disposed) notice.Text = UiText.Get("Cancelled"); }
        catch (Exception ex) { Trace.TraceWarning("Suggested tool operation: {0}", ex.GetType().Name); if (!disposed) { notice.Text = UiText.Get(ex.Message); toast.Show(notice.Text); } }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; UiText.Changed -= Localize;
        checking?.Cancel(); lifetime.Cancel();
    }
}
