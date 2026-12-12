using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace RtlTerminal.Skills;

internal sealed class SkillPackInstallDialog : Window
{
    private readonly SkillLibraryController controller;
    private readonly SkillPackDependencies dependencies;
    private readonly string packId;
    private readonly string? project;
    private readonly CancellationTokenSource stop = new();
    private readonly RadioButton global = new() { Content = UiText.Get("Global"), GroupName = "PackScope" };
    private readonly RadioButton local = new() { Content = UiText.Get("Current project"), GroupName = "PackScope" };
    private readonly CheckBox filesOnly = new() { Content = UiText.Get("Install skill files only"), Margin = new Thickness(0, 4, 0, 8) };
    private readonly StackPanel skills = new(), tools = new(), details = new();
    private Expander? detailsExpander;
    private readonly TextBlock location = Text(""), status = Text("Checking requirements...");
    private readonly ProgressBar progress = new() { Height = 4, IsIndeterminate = true, Margin = new Thickness(0, 8, 0, 10) };
    private readonly Button install = new() { Content = UiText.Get("Install"), IsDefault = true, IsEnabled = false, MinWidth = 100 };
    private readonly Button cancel = new() { Content = UiText.Get("Cancel"), IsCancel = true, MinWidth = 80 };
    private readonly Dictionary<string, TextBlock> indicators = [];
    private CancellationTokenSource? previewStop;
    private SkillPackPlan? plan;
    private bool initializing = true, running, closed, done, closeAfterCancel;
    private int generation;

    internal SkillPackInstallDialog(SkillLibraryController controller, string packId, string name, string? project,
        ResourceDictionary resources, SkillPackDependencies? dependencies = null)
    {
        this.controller = controller; this.packId = packId; this.project = project;
        this.dependencies = dependencies ?? new();
        Title = UiText.Get("Install pack"); Width = 520; MaxHeight = 740; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; ShowInTaskbar = false;
        Background = Brushes.Transparent; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        FontFamily = new("Segoe UI"); FontSize = 13;
        Resources.MergedDictionaries.Add(resources); SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        WindowWorkArea.AttachDialog(this, 520, 740);
        var frame = new Border { CornerRadius = new(12), BorderThickness = new(1), Margin = new(10), Padding = new(20) };
        frame.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
        var root = new Grid();
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var body = new StackPanel();
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        root.Children.Add(scroll);
        var heading = Text(name, 19, true);
        var dragHeader = new Border { Background = Brushes.Transparent, Child = heading, Padding = new Thickness(0, 3, 0, 7), Cursor = System.Windows.Input.Cursors.SizeAll };
        dragHeader.ToolTip = UiText.Get("Drag to move");
        AutomationProperties.SetAutomationId(dragHeader, "PackDialogDragHandle");
        dragHeader.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 1 && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) { e.Handled = true; DragMove(); } };
        body.Children.Add(dragHeader);
        if (controller.Catalog is { } catalog && controller.RepositoryStats is { } statistics &&
            catalog.Packs.FirstOrDefault(p => p.Text("id") == packId) is { ValueKind: System.Text.Json.JsonValueKind.Object } pack)
        {
            var sources = statistics.ForPack(pack, catalog);
            var repository = Text(sources.Length == 1 ? sources[0].FullName + "  ·  " + SkillStatisticsText.Counts(sources[0]) :
                UiText.Format("{0} distinct repositories", sources.Length), 11);
            repository.ToolTip = string.Join("\n", sources.Select(s => s.FullName + "  ·  " + SkillStatisticsText.Counts(s)));
            body.Children.Add(repository);
        }
        body.Children.Add(Text("Install this pack and its required tools", 12));
        var scopes = new UniformGrid { Columns = 2, Margin = new(0, 10, 0, 8) };
        global.Style = local.Style = SkillInstallDialog.ScopeStyle(); scopes.Children.Add(local); scopes.Children.Add(global);
        local.IsEnabled = project is not null && Directory.Exists(project) && controller.ProjectTarget("shared", project) is not null;
        global.IsChecked = true;
        local.ToolTip = project; body.Children.Add(scopes);
        filesOnly.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); body.Children.Add(filesOnly);
        filesOnly.ToolTip = UiText.Get("Skip tool installation. Runtime requirements remain visible.");
        location.FontSize = 11; location.FlowDirection = FlowDirection.LeftToRight; body.Children.Add(location);
        body.Children.Add(Text("Skills", 13, true)); body.Children.Add(skills);
        body.Children.Add(Text("Required tools", 13, true)); body.Children.Add(tools);
        var technical = new Expander { Header = UiText.Get("Details"), Content = details, Margin = new(0, 8, 0, 6) };
        technical.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); body.Children.Add(technical);
        detailsExpander = technical;
        body.Children.Add(Text("Installs standard skill files. Agent execution is not isolated.", 11));
        var footer = new StackPanel(); Grid.SetRow(footer, 1); root.Children.Add(footer);
        footer.Children.Add(new ScrollViewer { Content = status, MaxHeight = 60, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        footer.Children.Add(progress);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel); buttons.Children.Add(install); footer.Children.Add(buttons);
        install.SetResourceReference(ForegroundProperty, "AccentBrush");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(progress, UiText.Get("Installation progress"));
        frame.Child = root; Content = frame;
        global.Checked += ScopeChanged; local.Checked += ScopeChanged;
        filesOnly.Checked += ScopeChanged; filesOnly.Unchecked += ScopeChanged;
        install.Click += Install_Click;
        cancel.Click += (_, _) => { if (running) { stop.Cancel(); status.Text = UiText.Get("Cancelling..."); } else Close(); };
        Loaded += async (_, _) => { if (!initializing) return; initializing = false; await PreviewAsync(); };
        Closing += (_, e) => { if (running) { closeAfterCancel = true; stop.Cancel(); e.Cancel = true; } };
        Closed += (_, _) => { closed = true; previewStop?.Cancel(); stop.Cancel(); };
    }

    private async void ScopeChanged(object sender, RoutedEventArgs e)
    {
        if (!initializing && !running && !closed) await PreviewAsync();
    }

    private async Task PreviewAsync()
    {
        previewStop?.Cancel();
        previewStop?.Dispose();
        previewStop = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, controller.Token);
        var ct = previewStop.Token; var current = ++generation;
        plan = null; install.IsEnabled = false; progress.Visibility = Visibility.Visible; progress.IsIndeterminate = true;
        status.Text = UiText.Get("Checking requirements...");
        skills.Children.Clear(); tools.Children.Clear(); details.Children.Clear(); indicators.Clear();
        var context = local.IsChecked == true ? project : null;
        location.Text = context ?? UiText.Get("Global");
        try
        {
            var next = await controller.PreviewPackAsync(packId, context, ct, dependencies, filesOnly: filesOnly.IsChecked == true);
            if (closed || current != generation) return;
            plan = next;
            foreach (var item in next.Skills)
            {
                var state = item.Installed ? "Already installed" : item.Error is not null ? "Unavailable" :
                    item.Targets.Any(t => t.Error is not null) ? "Partial installation" :
                    item.Targets.Any(t => t.PreserveExisting) ? "Existing copy will be backed up" : "Ready to install";
                AddRow(skills, "skill:" + item.Entry.Id, item.Entry.DisplayName, state, item.Installed);
                foreach (var target in item.Targets) details.Children.Add(Text(target.Target.AgentName + " · " +
                    Path.Combine(target.Target.Root, item.Entry.Name), 10));
                if (item.Targets.Any(t => t.PreserveExisting))
                    skills.Children.Add(Text("Existing copies will be preserved outside the skills directory before installation.", 11));
            }
            foreach (var group in next.Dependencies.GroupBy(d => d.PackageIdentity))
            {
                var passed = group.All(d => d.State == SkillRequirementState.Passed);
                var state = passed ? "Installed" : next.FilesOnly ? "Required to run" : group.Where(d => d.State != SkillRequirementState.Passed).All(d => SkillPackDependencies.CanInstall(d, context)) ? "Will install" : "Unavailable";
                var name = string.Join(" + ", group.Select(d => d.Name + (d.Browser == "" ? "" : " · " + d.Browser)));
                var label = AddRow(tools, "tool:" + group.First().Key, name, state, passed);
                foreach (var dependency in group)
                {
                    indicators["tool:" + dependency.Key] = label;
                    details.Children.Add(Text(dependency.Name + " " + dependency.Constraint + " · " +
                        UiText.Get(dependency.Detail ?? state) + " · " + (context ?? UiText.Get("Global")), 11));
                }
                var command = Text(SkillPackDependencies.Describe(group.First(), context), 10);
                command.FlowDirection = FlowDirection.LeftToRight; details.Children.Add(command);
            }
            if (next.Dependencies.Length == 0) tools.Children.Add(Text("No additional tools required", 11));
            status.Text = UiText.Format("{0} skills · {1} already installed · {2} required tools",
                next.Skills.Length, next.Skills.Count(s => s.Installed), next.Dependencies.Select(d => d.PackageIdentity).Distinct().Count());
            install.IsEnabled = next.Skills.Any(s => !s.Installed && s.Error is null);
            if (next.Skills.All(s => s.Installed)) status.Text = UiText.Get("This pack is already installed");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack preview: {0}", ex.GetType().Name); if (!closed && current == generation) status.Text = UiText.Get(ex.Message); }
        finally { if (!closed && current == generation) progress.Visibility = Visibility.Collapsed; }
    }

    private TextBlock AddRow(Panel panel, string key, string name, string state, bool installed)
    {
        var row = new DockPanel { Margin = new(0, 4, 0, 5) };
        var indicator = Text((installed ? "✓ " : "○ ") + UiText.Get(state), 11, installed);
        indicator.MaxWidth = 180; indicator.TextTrimming = TextTrimming.CharacterEllipsis;
        indicator.VerticalAlignment = VerticalAlignment.Center;
        indicator.SetResourceReference(TextBlock.ForegroundProperty, installed ? "AiInstalledBadgeForegroundBrush" : "MutedForegroundBrush");
        DockPanel.SetDock(indicator, Dock.Right); row.Children.Add(indicator);
        var label = Text(name, 13, true); label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new(0, 0, 10, 0); row.Children.Add(label);
        indicators[key] = indicator; panel.Children.Add(row); return indicator;
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (done) { Close(); return; }
        if (plan is null || running || !install.IsEnabled) return;
        running = true; filesOnly.IsEnabled = install.IsEnabled = global.IsEnabled = local.IsEnabled = false;
        progress.Visibility = Visibility.Visible; progress.IsIndeterminate = true;
        try
        {
            var result = await controller.InstallPackAsync(plan, new Progress<PackInstallProgress>(p =>
            {
                if (closed || !running) return;
                status.Text = UiText.Get(p.Stage);
                progress.IsIndeterminate = p.Download is not null && p.Download.Percentage is null;
                progress.Value = p.Total > 0 ? 100.0 * p.Completed / p.Total : 0;
                if (indicators.TryGetValue(p.Key, out var label))
                {
                    var okay = p.Stage is "Installed" or "Already installed";
                    label.Text = (okay ? "✓ " : p.Stage is "Failed" or "Partial installation" ? "✕ " : "◌ ") + UiText.Get(p.Stage);
                    label.ToolTip = p.Detail;
                    label.SetResourceReference(TextBlock.ForegroundProperty, okay ? "AiInstalledBadgeForegroundBrush" :
                        p.Stage is "Failed" or "Partial installation" ? "AiFailedBadgeForegroundBrush" : "AccentBrush");
                }
                if (p.Stage == "Failed" && p.Detail is not null)
                    details.Children.Add(Text(p.Key + " · " + UiText.Get(p.Detail), 11));
            }), stop.Token, dependencies);
            if (!closed)
            {
                foreach (var skill in result.Skills)
                {
                    foreach (var target in skill.Targets.Where(t => !t.Success))
                        details.Children.Add(Text(target.Target.AgentName + " · " + target.Target.Root + "\n" + UiText.Get(target.Message), 11));
                    if (indicators.TryGetValue("skill:" + skill.SkillId, out var label))
                    {
                        label.Text = (skill.Success ? "✓ " : "✕ ") + UiText.Get(skill.Success ? skill.AlreadyInstalled ? "Already installed" : "Installed" : "Needs review");
                        label.ToolTip = UiText.Get(skill.Message);
                        label.SetResourceReference(TextBlock.ForegroundProperty, skill.Success ? "AiInstalledBadgeForegroundBrush" : "AiFailedBadgeForegroundBrush");
                    }
                }
                foreach (var record in controller.Installed.Where(r => r.PreviousContentBackup is not null &&
                    result.Skills.Any(s => s.SkillId == r.SkillId)).DistinctBy(r => r.PreviousContentBackup))
                    details.Children.Add(Text(UiText.Get("Previous copy preserved") + " · " + record.PreviousContentBackup, 11));
                if (result.Skills.Any(s => !s.Success) && detailsExpander is not null) detailsExpander.IsExpanded = true;
                if (result.Cancelled)
                    foreach (var item in plan.Skills.Where(s => !result.Skills.Any(r => r.SkillId == s.Entry.Id) && !s.Installed))
                        if (indicators.TryGetValue("skill:" + item.Entry.Id, out var label)) label.Text = UiText.Get("Cancelled");
                status.Text = result.Cancelled ? UiText.Get("Cancelled") : UiText.Format("{0} installed · {1} already installed · {2} need review",
                    result.Skills.Count(s => s.Success && !s.AlreadyInstalled), result.Skills.Count(s => s.AlreadyInstalled),
                    result.Skills.Count(s => !s.Success) + plan.Skills.Length - result.Skills.Length);
                if (!result.Cancelled) { progress.IsIndeterminate = false; progress.Value = 100; }
            }
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Pack installation: {0}", ex.GetType().Name); if (!closed) status.Text = UiText.Get(ex.Message); }
        finally
        {
            running = false; done = true;
            if (!closed) { install.Content = UiText.Get("Close"); install.IsEnabled = true; cancel.Visibility = Visibility.Collapsed; }
            if (closeAfterCancel && !closed) Close();
        }
    }

    private static TextBlock Text(string text, double size = 13, bool bold = false)
    {
        var block = new TextBlock { Text = UiText.Get(text), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 5) };
        block.SetResourceReference(TextBlock.ForegroundProperty, bold ? "ChromeForegroundBrush" : "MutedForegroundBrush");
        return block;
    }
}
