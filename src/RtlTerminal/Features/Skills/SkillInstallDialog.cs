using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace RtlTerminal.Skills;

internal sealed class SkillInstallDialog : Window
{
    private readonly SkillLibraryController controller;
    private readonly SkillEntry entry;
    private readonly string? project;
    private readonly bool uninstall;
    private readonly StackPanel rows = new();
    private readonly TextBlock status = Label("Detecting agents..."), destination = Label("");
    private readonly Button action = new() { MinWidth = 100, IsDefault = true, IsEnabled = false };
    private readonly Button close = new() { Content = UiText.Get("Cancel"), MinWidth = 80, IsCancel = true };
    private readonly RadioButton projectOption = new() { Content = UiText.Get("Current project"), GroupName = "Scope" };
    private readonly RadioButton globalOption = new() { Content = UiText.Get("Global"), GroupName = "Scope" };
    private readonly Dictionary<string, ToggleButton> choices = [];
    private readonly HashSet<string> successful = [];
    private readonly HashSet<string> selectedGlobal = [];
    private string? selectedProject;
    private readonly StackPanel dependencies = new(), summary = new();
    private readonly WrapPanel selection = new();
    private readonly Dictionary<string, CheckBox> dependencyChoices = [];
    private readonly SkillDependencyInstaller dependencyInstaller;
    private int requirementGeneration;
    private int scopeGeneration;
    private bool initializing = true, preparing;
    private readonly CancellationTokenSource operationStop = new();
    private SkillDependencyPlan? preparedPlan;
    private bool requirementsReady;
    private bool globalInitialized;
    private readonly ProgressBar progressBar = new() { Height = 4, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 5, 0, 5) };
    private bool running, finished, closed, closeAfterStop;
    private SkillInstallRecord[] removals = [];
    internal SkillInstallDialog(SkillLibraryController controller, SkillEntry entry, string? project, ResourceDictionary styles, bool uninstall = false, Func<Task>? loadAgents = null, SkillDependencyInstaller? dependencyInstaller = null)
    {
        this.dependencyInstaller = dependencyInstaller ?? new();
        this.controller = controller; this.entry = entry; this.project = project; this.uninstall = uninstall;
        Title = UiText.Get(uninstall ? "Uninstall skill" : "Install skill"); Width = Math.Min(520, SystemParameters.WorkArea.Width - 40); SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Min(760, Math.Max(360, SystemParameters.WorkArea.Height - 60)); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; ShowInTaskbar = false; Background = Brushes.Transparent;
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        Resources.MergedDictionaries.Add(styles); SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        var frame = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(22), Margin = new Thickness(10), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = .22 } };
        frame.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush"); frame.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
        var shell = new Grid(); shell.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); shell.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var body = new StackPanel(); var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        shell.Children.Add(scroll); var footer = new StackPanel(); Grid.SetRow(footer, 1); shell.Children.Add(footer); frame.Child = shell; Content = frame;
        var heading = new DockPanel();
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2,2 L14,2 14,17 2,17 Z M5,6 L11,6 M5,10 L11,10"), Width = 18, Height = 22, Stretch = Stretch.Uniform, StrokeThickness = 1.5, Margin = new Thickness(0, 0, 10, 5) };
        icon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "AccentBrush"); heading.Children.Add(icon); heading.Children.Add(Label(Title, 21, true));
        heading.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 1) DragMove(); };
        body.Children.Add(heading); body.Children.Add(Label(entry.DisplayName, 15, true));
        body.Children.Add(Label(entry.Publisher, 11));
        if (!uninstall)
        {
            var scope = new UniformGrid { Columns = 2, Margin = new Thickness(0, 14, 0, 10) };
            foreach (var radio in new[] { projectOption, globalOption }) { radio.Style = ScopeStyle(); scope.Children.Add(radio); }
            projectOption.IsEnabled = project is not null && Directory.Exists(project) && controller.ProjectTarget("claude", project) is not null;
            projectOption.ToolTip = projectOption.IsEnabled ? project : UiText.Get("Open Skill Library from a Windows project terminal to use this option");
            projectOption.IsChecked = projectOption.IsEnabled; globalOption.IsChecked = !projectOption.IsEnabled;
            projectOption.Checked += ScopeChanged; globalOption.Checked += ScopeChanged; body.Children.Add(scope);
        }
        destination.FontSize = 11; destination.TextWrapping = TextWrapping.Wrap; destination.Margin = new Thickness(0, 0, 0, 10); body.Children.Add(destination);
        body.Children.Add(rows);
        if (!uninstall)
        {
            foreach (var select in new[] { true, false })
            {
                var button = new Button { Content = UiText.Get(select ? "Select all" : "Deselect all"), Margin = new Thickness(0, 4, 6, 6) };
                button.Click += (_, _) => { if (!running && !preparing && globalOption.IsChecked == true) foreach (var choice in choices.Values.Where(c => c.IsEnabled)) choice.IsChecked = select; };
                selection.Children.Add(button);
            }
            body.Children.Add(selection); body.Children.Add(dependencies); body.Children.Add(summary);
        }
        if (!uninstall)
        {
            var license = entry.Data.GetProperty("license");
            var review = Label(license.Text("spdx") + " · " + UiText.Get(entry.Data.GetProperty("security").Text("reviewStatus")), 11);
            review.ToolTip = license.Text("notes"); review.Margin = new Thickness(0, 12, 0, 4); body.Children.Add(review);
            body.Children.Add(Label("Skill scripts will not run. Only explicitly selected tools can be installed.", 11));
        }
        status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 10); footer.Children.Add(status);
        progressBar.SetResourceReference(ForegroundProperty, "AccentBrush"); footer.Children.Add(progressBar);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        action.Content = UiText.Get(uninstall ? "Uninstall" : "Install");
        action.SetResourceReference(ForegroundProperty, uninstall ? "AiFailedBadgeForegroundBrush" : "AccentBrush");
        buttons.Children.Add(close); buttons.Children.Add(action); footer.Children.Add(buttons);
        action.Click += Execute_Click; close.Click += (_, _) => { if (running || preparing) operationStop.Cancel(); else Close(); };
        Closing += (_, e) => { if (running || preparing) { closeAfterStop = true; operationStop.Cancel(); e.Cancel = true; } }; Closed += (_, _) => { closed = true; operationStop.Cancel(); };
        Loaded += async (_, _) =>
        {
            try
            {
                if (!uninstall)
                {
                    status.Text = UiText.Get("Checking requirements...");
                    await (loadAgents?.Invoke() ?? controller.CheckAgentsAsync(operationStop.Token));
                    await RefreshDependenciesAsync();
                }
                initializing = false; requirementsReady = true;
                if (!closed) BuildRows();
            }
            catch (Exception ex) { if (!closed) { status.Text = ex.Message; action.IsEnabled = false; } }
        };
    }
    private async Task RefreshDependenciesAsync()
    {
        var generation = ++requirementGeneration;
        var contextProject = projectOption.IsChecked == true ? project : null;
        var result = await Task.Run(() => dependencyInstaller.CheckAsync(entry, contextProject, operationStop.Token), operationStop.Token);
        if (closed || generation != requirementGeneration) return;
        if (contextProject != (projectOption.IsChecked == true ? project : null)) { await RefreshDependenciesAsync(); return; }
        dependencies.Children.Clear(); dependencyChoices.Clear();
        var packages = new HashSet<string>();
        foreach (var optional in new[] { false, true })
        {
            dependencies.Children.Add(Label(optional ? "Optional tools" : "Required tools", 13, true));
            foreach (var option in result.Where(o => o.Requirement.Optional == optional))
            {
                var passed = option.Requirement.State == SkillRequirementState.Passed;
                var state = option.Requirement.State;
                var text = Label((passed ? "✓ " : state is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "✕ " : "? ") + option.Requirement.Name + " · " + UiText.Get(passed ? "Installed" : state == SkillRequirementState.Missing ? "Not installed" : state.ToString()) + " · " + option.Requirement.Detail, 11);
                if (passed) text.SetResourceReference(TextBlock.ForegroundProperty, "AiInstalledBadgeForegroundBrush");
                else text.SetResourceReference(TextBlock.ForegroundProperty, option.Requirement.State is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "AiFailedBadgeForegroundBrush" : "AiAbsentBadgeForegroundBrush");
                dependencies.Children.Add(text);
                if (option.CanInstall && packages.Add(option.PackageIdentity))
                {
                    var check = new CheckBox { Content = UiText.Get("Install") + " · " + option.Tool!.Name, IsChecked = !optional, IsEnabled = !running, Margin = new Thickness(0, 2, 0, 5) };
                    check.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
                    check.Checked += (_, _) => { preparedPlan = null; action.Content = UiText.Get("Install"); }; check.Unchecked += (_, _) => { preparedPlan = null; action.Content = UiText.Get("Install"); };
                    dependencyChoices[option.Requirement.Id] = check; dependencies.Children.Add(check);
                }
                else if (option.CanInstall)
                    dependencies.Children.Add(Label("Included in the selected shared package", 10));
                else if (!passed && option.Tool is { } tool && !option.CanInstall)
                {
                    var link = new Button { Content = UiText.Get("Official documentation"), ToolTip = tool.Website };
                    link.Click += (_, _) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tool.Website) { UseShellExecute = true }); }
                        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skill dependency documentation: {0}", ex.GetType().Name); status.Text = UiText.Get("Could not open official documentation"); }
                    }; dependencies.Children.Add(link);
                }
                else if (!passed) dependencies.Children.Add(Label("Manual verification or installation required", 10));
            }
        }
    }
    private async void ScopeChanged(object sender, RoutedEventArgs e)
    {
        BuildRows();
        if (initializing || running || closed || preparing) return;
        var generation = ++scopeGeneration;
        requirementsReady = false; status.Text = UiText.Get("Checking requirements..."); UpdateAction();
        var succeeded = false;
        try { await RefreshDependenciesAsync(); succeeded = true; }
        catch (Exception ex) { if (!closed) status.Text = ex.Message; }
        finally { if (generation == scopeGeneration) { requirementsReady = succeeded; if (!closed) { if (succeeded) BuildRows(); else UpdateAction(); } } }
    }
    private static Style ScopeStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Surface");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5)); border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush"); border.SetResourceReference(Border.BackgroundProperty, "ToolbarBrush");
        border.SetValue(Border.PaddingProperty, new Thickness(8));
        var label = new FrameworkElementFactory(typeof(ContentPresenter)); label.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); border.AppendChild(label);
        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = border };
        var selected = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentBrush"), "Surface"));
        selected.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("AccentBrush"))); template.Triggers.Add(selected);
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("FocusBrush"), "Surface")); template.Triggers.Add(focus);
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false }; disabled.Setters.Add(new Setter(OpacityProperty, .45)); template.Triggers.Add(disabled);
        var style = new Style(typeof(RadioButton)); style.Setters.Add(new Setter(TemplateProperty, template));
        style.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("ChromeForegroundBrush"))); style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 6, 0))); return style;
    }
    private static TextBlock Label(string text, double size = 13, bool bold = false)
    {
        var label = new TextBlock { Text = UiText.Get(text), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
        label.SetResourceReference(TextBlock.ForegroundProperty, bold ? "ChromeForegroundBrush" : "MutedForegroundBrush"); return label;
    }
    private void BuildRows()
    {
        if (closed || running) return; rows.Children.Clear(); choices.Clear();
        selection.Visibility = globalOption.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        preparedPlan = null; summary.Children.Clear(); action.Content = UiText.Get(uninstall ? "Uninstall" : "Install");
        if (uninstall)
        {
            removals = controller.InstalledFor(entry, project);
            foreach (var record in removals)
                Add(record.InstallationId, record.AgentId + " · " + UiText.Get(record.Scope == "User" ? "Global" : "Current project"), record.Destination, true, false);
            destination.Text = UiText.Get("Only selected managed copies will be removed");
        }
        else
        {
            var global = globalOption.IsChecked == true;
            if (global && !globalInitialized) { foreach (var target in controller.Targets.Where(t => entry.Compatibility(t.AgentId) != "incompatible")) selectedGlobal.Add(target.AgentId); globalInitialized = true; }
            foreach (var candidate in controller.Targets.OrderBy(t => t.AgentName))
            {
                var target = global ? candidate : project is null ? null : controller.ProjectTarget(candidate.AgentId, project);
                if (target is null) continue;
                if (!global && selectedProject is null) selectedProject = target.AgentId;
                Add(target.AgentId, target.AgentName, Path.Combine(target.Root, entry.Name), global ? selectedGlobal.Contains(target.AgentId) : selectedProject == target.AgentId, !global,
                    entry.Compatibility(target.AgentId) != "incompatible");
            }
            destination.Text = global ? UiText.Get("Available in all projects for the selected agents") : project;
            destination.FlowDirection = global ? FlowDirection : FlowDirection.LeftToRight;
        }
        status.Text = choices.Count == 0 ? UiText.Get("No supported installed agents were found") : UiText.Get("Choose where to install this skill");
        UpdateAction();
    }
    private void Add(string id, string name, string path, bool selected, bool radio, bool supported = true)
    {
        var body = new StackPanel();
        var heading = new DockPanel();
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,1 L5,5 1,9 M7,9 L13,9"), Width = 14, Height = 12, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Margin = new Thickness(0, 0, 7, 4) };
        icon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "MutedForegroundBrush"); heading.Children.Add(icon);
        var compatibility = Label("Windows · " + UiText.Get(entry.Compatibility(id)), 10);
        compatibility.ToolTip = entry.Compatibility(id) == "unknown" ? UiText.Get("Compatibility has not been verified") : UiText.Get(entry.Compatibility(id));
        if (entry.Compatibility(id) == "unknown") compatibility.SetResourceReference(TextBlock.ForegroundProperty, "AiAbsentBadgeForegroundBrush");
        DockPanel.SetDock(compatibility, Dock.Right); heading.Children.Add(compatibility);
        var agentName = Label(name, 13, true); agentName.FlowDirection = FlowDirection.LeftToRight; heading.Children.Add(agentName); body.Children.Add(heading);
        var pathText = Label(path, 10); pathText.FlowDirection = FlowDirection.LeftToRight;
        pathText.TextWrapping = TextWrapping.NoWrap; pathText.TextTrimming = TextTrimming.CharacterEllipsis; pathText.ToolTip = path; body.Children.Add(pathText);
        if (controller.InstalledFor(entry, project).Any(r => string.Equals(r.Destination, path, StringComparison.OrdinalIgnoreCase))) body.Children.Add(Label("Already installed", 11));
        ToggleButton toggle = radio ? new RadioButton { GroupName = "ProjectAgent" } : new CheckBox();
        toggle.Content = body; toggle.IsChecked = selected; toggle.IsEnabled = supported; toggle.Margin = new Thickness(0, 4, 0, 5); toggle.VerticalContentAlignment = VerticalAlignment.Center;
        toggle.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); toggle.ToolTip = supported ? path : UiText.Get("incompatible");
        choices[id] = toggle; rows.Children.Add(toggle);
        toggle.Checked += (_, _) => { preparedPlan = null; summary.Children.Clear(); action.Content = UiText.Get("Install"); if (radio) selectedProject = id; else selectedGlobal.Add(id); UpdateAction(); };
        toggle.Unchecked += (_, _) => { preparedPlan = null; summary.Children.Clear(); action.Content = UiText.Get("Install"); if (!radio) selectedGlobal.Remove(id); UpdateAction(); };
    }
    private void UpdateAction() => action.IsEnabled = !running && !preparing && (uninstall || requirementsReady) && choices.Any(c => c.Value.IsChecked == true && c.Value.IsEnabled);
    private async void Execute_Click(object sender, RoutedEventArgs e)
    {
        if (finished) { Close(); return; }
        if (!uninstall && preparedPlan is null)
        {
            preparing = true; action.IsEnabled = projectOption.IsEnabled = globalOption.IsEnabled = false;
            foreach (var choice in choices.Values) choice.IsEnabled = false;
            foreach (var choice in dependencyChoices.Values) choice.IsEnabled = false;
            try
            {
                var contextProject = projectOption.IsChecked == true ? project : null;
                var approvedDependencies = dependencyChoices.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToArray();
                preparedPlan = await Task.Run(() => dependencyInstaller.PrepareAsync(entry, contextProject, approvedDependencies, operationStop.Token), operationStop.Token);
                summary.Children.Clear();
                foreach (var plan in preparedPlan.Installations)
                {
                    summary.Children.Add(Label(plan.Tool.Name + " · Windows · " + plan.Method + " · " + plan.Scope, 11, true));
                    var preview = Label(plan.Preview + (plan.Destination is { } path ? "\n" + path : ""), 10);
                    preview.FlowDirection = FlowDirection.LeftToRight; preview.ToolTip = plan.Source; summary.Children.Add(preview);
                }
                foreach (var choice in choices.Where(c => c.Value.IsChecked == true)) summary.Children.Add(Label(choice.Value.ToolTip?.ToString() ?? choice.Key, 10));
                summary.Children.Add(Label("Only the listed tools and selected skill destinations will be changed", 11));
                action.Content = UiText.Get("Confirm install");
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally
            {
                foreach (var choice in dependencyChoices.Values) choice.IsEnabled = true;
                preparing = false; globalOption.IsEnabled = true;
                projectOption.IsEnabled = project is not null && Directory.Exists(project) && controller.ProjectTarget("claude", project) is not null;
                foreach (var choice in choices) choice.Value.IsEnabled = entry.Compatibility(choice.Key) != "incompatible";
                UpdateAction(); if (operationStop.IsCancellationRequested && !closed) Close();
            }
            return;
        }
        running = true; action.IsEnabled = projectOption.IsEnabled = globalOption.IsEnabled = false; close.IsEnabled = true;
        progressBar.Visibility = Visibility.Visible; progressBar.IsIndeterminate = true;
        controller.SetDownloadProgress(new Progress<Downloads.DownloadProgress>(p =>
        {
            if (closed || !running) return; status.Text = UiText.Get(p.Stage) + " · " + p.Bytes + (p.Total is { } total ? " / " + total : "");
            progressBar.IsIndeterminate = p.Percentage is null;
            if (p.Percentage is { } percent) progressBar.Value = percent;
        }));
        var chosen = choices.Where(c => c.Value.IsChecked == true && c.Value.IsEnabled).Select(c => c.Key).ToArray();
        foreach (var toggle in choices.Values) toggle.IsEnabled = false;
        foreach (var toggle in dependencyChoices.Values) toggle.IsEnabled = false;
        void SkillProgress() { if (!closed && controller.Progress is { } text) status.Text = UiText.Get("Installing for selected agents") + " · " + text; }
        controller.Changed += SkillProgress;
        using var busy = new ButtonBusyScope(action);
        try
        {
            status.Text = UiText.Get(uninstall ? "Removing..." : "Installing...");
            if (uninstall)
            {
                foreach (var id in chosen)
                {
                    var record = removals.Single(r => r.InstallationId == id); await controller.RemoveAsync(record);
                    if (!controller.Installed.Any(r => r.InstallationId == id)) successful.Add(id);
                }
            }
            else
            {
                await dependencyInstaller.InstallAsync(entry, projectOption.IsChecked == true ? project : null, preparedPlan!,
                    controller.CommandHost ?? ((_, _) => throw new NotSupportedException("Terminal command hosting is unavailable.")),
                    new Progress<RtlTerminal.Tools.ToolOperationProgress>(p =>
                    {
                        if (closed || !running) return;
                        status.Text = UiText.Get(p.Stage) + (p.Download is { } download ? " · " + download.Bytes + (download.Total is { } total ? " / " + total : "") : "");
                        progressBar.IsIndeterminate = p.Download?.Percentage is null;
                        if (p.Download?.Percentage is { } percent) progressBar.Value = percent;
                    }), operationStop.Token);
                await RefreshDependenciesAsync();
                var targets = chosen.Select(id => globalOption.IsChecked == true ? controller.Targets.Single(t => t.AgentId == id) : controller.ProjectTarget(id, project!)!).ToArray();
                foreach (var result in await controller.InstallManyAsync(entry, targets, operationStop.Token)) if (result.Success) successful.Add(result.Target.AgentId);
            }
            if (closed) return;
            foreach (var (id, toggle) in choices)
            {
                toggle.Content = Label((successful.Contains(id) ? "✓ " : "✕ ") + (uninstall ? removals.Single(r => r.InstallationId == id).AgentId : controller.Targets.First(t => t.AgentId == id).AgentName), 13, true);
                ((TextBlock)toggle.Content).SetResourceReference(TextBlock.ForegroundProperty, successful.Contains(id) ? "AiInstalledBadgeForegroundBrush" : "AiFailedBadgeForegroundBrush");
                toggle.Visibility = chosen.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
            }
            status.Text = operationStop.IsCancellationRequested ? UiText.Get("Cancelled") : chosen.All(successful.Contains) ? UiText.Get(uninstall ? "Managed skill removed" : "Skill installed — bytes verified") : UiText.Get(controller.Error ?? "Some installations could not be completed");
        }
        catch (OperationCanceledException) { if (!closed) status.Text = UiText.Get("Cancelled"); }
        catch (Exception ex) { if (!closed) status.Text = UiText.Get(ex.Message); }
        finally
        {
            running = false; finished = true; busy.Dispose();
            controller.Changed -= SkillProgress; controller.SetDownloadProgress(null); progressBar.Visibility = Visibility.Collapsed;
            if (!closed) { action.Content = UiText.Get("OK"); action.IsEnabled = close.IsEnabled = true; close.Visibility = Visibility.Collapsed; }
            if (closeAfterStop && !closed) Close();
        }
    }
}
