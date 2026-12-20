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
    private readonly string? catalogId;
    private readonly string? project;
    private readonly bool uninstall;
    private readonly StackPanel rows = new();
    private readonly TextBlock status = Label("Detecting agents..."), destination = Label("");
    private readonly TextBlock activity = Label("", 11);
    private readonly Button action = new() { MinWidth = 100, IsDefault = true, IsEnabled = false };
    private readonly Button close = new() { Content = UiText.Get("Cancel"), MinWidth = 80, IsCancel = true };
    private readonly RadioButton projectOption = new() { Content = UiText.Get("Current project"), GroupName = "Scope" };
    private readonly RadioButton globalOption = new() { Content = UiText.Get("Global"), GroupName = "Scope" };
    private readonly Dictionary<string, Border> choices = [];
    private readonly HashSet<string> successful = [];
    private readonly Dictionary<string, SkillTarget> destinations = [];
    private readonly StackPanel dependencies = new(), summary = new();
    private readonly Dictionary<string, CheckBox> dependencyChoices = [];
    private readonly SkillDependencyInstaller dependencyInstaller;
    private int requirementGeneration;
    private int scopeGeneration;
    private bool initializing = true, preparing, loaded;
    private readonly CancellationTokenSource operationStop = new();
    private SkillDependencyPlan? preparedPlan;
    private readonly CheckBox standard = new();
    private readonly CheckBox acceptIncomplete = new();
    private readonly StackPanel destinationPanel = new();
    private bool ToolsOnly => !uninstall && entry.LocalProfile is not null && standard.IsChecked != true;
    private bool requirementsReady;
    private readonly ProgressBar progressBar = new() { Height = 4, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 5, 0, 5) };
    private bool running, finished, closed, closeAfterStop;
    private SkillInstallRecord[] removals = [];
    internal SkillInstallDialog(SkillLibraryController controller, SkillEntry entry, string? project, ResourceDictionary styles, bool uninstall = false, Func<Task>? loadAgents = null, SkillDependencyInstaller? dependencyInstaller = null)
    {
        this.dependencyInstaller = dependencyInstaller ?? new();
        this.controller = controller; this.entry = entry; this.project = project; this.uninstall = uninstall;
        catalogId = controller.Catalog?.ContentId;
        Title = UiText.Get(uninstall ? "Uninstall skill" : "Install skill"); Width = Math.Min(520, SystemParameters.WorkArea.Width - 40); SizeToContent = SizeToContent.Height;
        MaxHeight = 760; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowWorkArea.AttachDialog(this, 520, 760);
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
        if (!uninstall && entry.LocalProfile is not null)
        {
            body.Children.Add(Label("Local execution unavailable. Agents can run upstream instructions outside RTL Terminal. Network access, credentials and charges are not controlled.", 12, true));
            standard.Content = Label("Install standard skill files without isolation", 13, true);
            standard.Margin = new Thickness(0, 6, 0, 0);
            standard.Checked += (_, _) => InvalidatePreview();
            standard.Unchecked += (_, _) => InvalidatePreview();
            body.Children.Add(standard);
        }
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
        if (!uninstall) { body.Children.Add(dependencies); body.Children.Add(summary); }
        destinationPanel.Children.Add(Label(uninstall ? "Managed destinations" : "This skill will be installed for all of the following AI agents:", 12, true));
        destinationPanel.Children.Add(rows);
        body.Children.Add(destinationPanel);
        if (!uninstall)
        {
            var license = entry.Data.GetProperty("license");
            var review = Label(license.Text("spdx") + " · " + UiText.Get(entry.Data.GetProperty("security").Text("reviewStatus")), 11);
            review.ToolTip = license.Text("notes"); review.Margin = new Thickness(0, 12, 0, 4); body.Children.Add(review);
            body.Children.Add(Label("Skill scripts will not run. Only explicitly selected tools can be installed.", 11));
            if (entry.Integrity.Array("externalPathReferences").Length > 0) body.Children.Add(Label("References outside the skill root are not installed or executed", 11));
        }
        status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 10);
        footer.Children.Add(new ScrollViewer { Content = status, MaxHeight = 72, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        progressBar.SetResourceReference(ForegroundProperty, "AccentBrush"); footer.Children.Add(progressBar);
        activity.MaxHeight = 64; activity.TextTrimming = TextTrimming.CharacterEllipsis; footer.Children.Add(activity);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        action.Content = UiText.Get(uninstall ? "Uninstall" : "Install");
        action.SetResourceReference(ForegroundProperty, uninstall ? "AiFailedBadgeForegroundBrush" : "AccentBrush");
        buttons.Children.Add(close); buttons.Children.Add(action); footer.Children.Add(buttons);
        action.Click += Execute_Click; close.Click += (_, _) => { if (running || preparing) operationStop.Cancel(); else Close(); };
        Closing += (_, e) => { if (running || preparing) { closeAfterStop = true; operationStop.Cancel(); e.Cancel = true; } }; Closed += (_, _) => { closed = true; operationStop.Cancel(); };
        Loaded += async (_, _) =>
        {
            if (loaded) return; loaded = true;
            try
            {
                if (!uninstall)
                {
                    status.Text = UiText.Get("Checking requirements...");
                    await (loadAgents?.Invoke() ?? Task.CompletedTask);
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
        using var feedback = new SkillOperationActivity(activity, () => null);
        feedback.Report("Checking requirements...", UiText.Get("Using cached tool results. No applications will be installed."));
        var generation = ++requirementGeneration;
        var contextProject = projectOption.IsChecked == true ? project : null;
        var result = await Task.Run(() => dependencyInstaller.CheckAsync(entry, contextProject, operationStop.Token), operationStop.Token);
        if (closed || generation != requirementGeneration) return;
        if (contextProject != (projectOption.IsChecked == true ? project : null)) { await RefreshDependenciesAsync(); return; }
        dependencies.Children.Clear(); dependencyChoices.Clear();
        var packages = new HashSet<string>();
        var needsNode = result.Any(o => o.Requirement.Id == "runtime/node" && o.Requirement.State != SkillRequirementState.Passed);
        foreach (var optional in new[] { false, true })
        {
            if (!result.Any(o => o.Requirement.Optional == optional)) continue;
            dependencies.Children.Add(Label(optional ? "Optional tools" : "Required tools", 13, true));
            foreach (var option in result.Where(o => o.Requirement.Optional == optional))
            {
                var passed = option.Requirement.State == SkillRequirementState.Passed;
                var state = option.Requirement.State;
                var stateLabel = UiText.Get(passed ? "Installed" : state == SkillRequirementState.Missing ? "Not installed" : state.ToString());
                var extra = UiText.Get(option.Requirement.Detail);
                var text = Label((passed ? "✓ " : state is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "✕ " : "? ") + option.Requirement.Name + " " + option.Constraint + " · " + stateLabel +
                    (extra == stateLabel || option.CanInstall ? "" : " · " + extra), 12);
                if (passed) text.SetResourceReference(TextBlock.ForegroundProperty, "AiInstalledBadgeForegroundBrush");
                else text.SetResourceReference(TextBlock.ForegroundProperty, option.Requirement.State is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "AiFailedBadgeForegroundBrush" : "AiAbsentBadgeForegroundBrush");
                dependencies.Children.Add(text);
                if (option.CanInstall && needsNode && (option.Release is not null || option.Tool?.Package.Method == Tools.ToolInstallMethod.Npm))
                    dependencies.Children.Add(Label("Prepare Node.js and npm first, then reopen this dialog.", 11));
                else if (option.CanInstall && packages.Add(option.PackageIdentity))
                {
                    var packageName = option.Tool?.Id == "node" ? "Node.js LTS + npm" : option.Tool?.Name ?? option.Requirement.Name;
                    var check = new CheckBox { Content = UiText.Get("Install") + " · " + packageName, IsChecked = !optional, IsEnabled = !running, Margin = new Thickness(0, 2, 0, 5) };
                    check.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
                    check.Checked += (_, _) => InvalidatePreview(); check.Unchecked += (_, _) => InvalidatePreview();
                    dependencyChoices[option.Requirement.Id] = check; dependencies.Children.Add(check);
                }
                else if (option.CanInstall)
                    dependencies.Children.Add(Label("Included in the selected shared package", 10));
                else if (!passed && (option.Tool?.Website ?? Tools.ToolRegistry.Manual(option.Requirement.Id)?.Documentation) is { } website)
                {
                    var link = new Button { Content = UiText.Get("Official documentation"), ToolTip = website };
                    link.Click += (_, _) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(website) { UseShellExecute = true }); }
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
    internal static Style ScopeStyle()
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
        if (closed || running) return;
        rows.Children.Clear(); choices.Clear(); destinations.Clear();
        preparedPlan = null; summary.Children.Clear(); action.Content = UiText.Get(uninstall ? "Uninstall" : "Install");
        if (uninstall)
        {
            removals = controller.AllInstalledFor(entry);
            foreach (var record in removals) Add(record.InstallationId, record.AgentId + " / " + record.Scope, record.Destination);
            destination.Text = UiText.Get("All managed copies across all scopes will be removed. Local edits remain protected.");
        }
        else
        {
            foreach (var target in controller.UniversalTargets(entry, globalOption.IsChecked == true ? null : project))
            {
                var key = target.AgentId + "|" + target.Root;
                destinations[key] = target; Add(key, target.AgentName, Path.Combine(target.Root, entry.Name));
            }
            destination.Text = globalOption.IsChecked == true ? UiText.Get("Global") : project;
            destination.FlowDirection = globalOption.IsChecked == true ? FlowDirection : FlowDirection.LeftToRight;
        }
        status.Text = UiText.Get(uninstall ? "Managed destinations" : ToolsOnly ? "Prepare tools only. No skill files will be installed." : "Choose where to install this skill"); UpdateAction();
    }
    private void Add(string id, string name, string path)
    {
        var body = new StackPanel(); body.Children.Add(Label(">_ " + name, 12, true));
        var location = Label(path, 10); location.FlowDirection = FlowDirection.LeftToRight;
        location.TextWrapping = TextWrapping.NoWrap; location.TextTrimming = TextTrimming.CharacterEllipsis; location.ToolTip = path; body.Children.Add(location);
        var card = new Border { Child = body, Margin = new Thickness(0, 3, 0, 3) };
        if (!uninstall) body.Children.Add(Label(controller.AllInstalledFor(entry).Any(r => string.Equals(r.Destination, path, StringComparison.OrdinalIgnoreCase)) ? "Managed copy will be verified" : "Will install", 10));
        choices[id] = card; rows.Children.Add(card);
    }
    private void InvalidatePreview()
    {
        preparedPlan = null;
        summary.Children.Clear();
        status.Text = UiText.Get(ToolsOnly ? "Prepare tools only. No skill files will be installed." : "Choose where to install this skill");
        UpdateAction();
    }

    private void UpdateAction()
    {
        if (finished || running) return;
        destinationPanel.Visibility = ToolsOnly ? Visibility.Collapsed : Visibility.Visible;
        if (!uninstall && preparedPlan is null) action.Content = UiText.Get(ToolsOnly ? "Prepare tools" : "Install");
        action.IsEnabled = !preparing && (uninstall || requirementsReady) &&
            (ToolsOnly ? dependencyChoices.Values.Any(x => x.IsChecked == true) : choices.Count > 0);
    }
    private async void Execute_Click(object sender, RoutedEventArgs e)
    {
        if (finished) { Close(); return; }
        if (!action.IsEnabled) return;
        if (!uninstall && controller.Catalog?.ContentId != catalogId)
        {
            status.Text = UiText.Get("Catalog changed. Reopen this skill to review its requirements.");
            action.IsEnabled = false;
            return;
        }
        if (!uninstall && preparedPlan is null)
        {
            preparing = true; standard.IsEnabled = action.IsEnabled = projectOption.IsEnabled = globalOption.IsEnabled = false;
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
                foreach (var browser in preparedPlan.Browsers)
                    summary.Children.Add(Label("Use installed Chrome for HyperFrames or download the pinned Chromium build", 11));
                if (!ToolsOnly)
                    foreach (var target in destinations.Values) summary.Children.Add(Label(Path.Combine(target.Root, entry.Name), 10));
                summary.Children.Add(Label(ToolsOnly ? "Prepare tools only. No skill files will be installed." : "Only the listed tools and selected skill destinations will be changed", 11));
                acceptIncomplete.IsChecked = false;
                if (!ToolsOnly && preparedPlan.Options.Any(o => !o.Requirement.Optional &&
                    o.Requirement.State != SkillRequirementState.Passed && !preparedPlan.Includes(o.PackageIdentity)))
                {
                    summary.Children.Add(Label("Skill files can be installed. Missing runtimes must be prepared before use.", 12, true));
                }
                action.Content = UiText.Get("Confirm install");
                summary.BringIntoView();
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally
            {
                foreach (var choice in dependencyChoices.Values) choice.IsEnabled = true;
                preparing = false; standard.IsEnabled = globalOption.IsEnabled = true;
                projectOption.IsEnabled = project is not null && Directory.Exists(project) && controller.ProjectTarget("claude", project) is not null;
                foreach (var choice in choices.Values) choice.IsEnabled = true;
                UpdateAction(); if (operationStop.IsCancellationRequested && !closed) Close();
            }
            return;
        }
        running = true; acceptIncomplete.IsEnabled = standard.IsEnabled = action.IsEnabled = projectOption.IsEnabled = globalOption.IsEnabled = false; close.IsEnabled = true;
        foreach (var choice in dependencyChoices.Values) choice.IsEnabled = false;
        progressBar.Visibility = Visibility.Visible; progressBar.IsIndeterminate = true;
        using var feedback = new SkillOperationActivity(activity, () => controller.Progress);
        feedback.Report("Preparing", entry.DisplayName);
        controller.SetDownloadProgress(new Progress<Downloads.DownloadProgress>(p =>
        {
            if (!closed && running) feedback.Report(p.Stage, entry.DisplayName, p);
            if (closed || !running) return; status.Text = UiText.Get(p.Stage) + " · " + p.Bytes + (p.Total is { } total ? " / " + total : "");
            progressBar.IsIndeterminate = p.Percentage is null;
            if (p.Percentage is { } percent) progressBar.Value = percent;
        }));
        var chosen = choices.Keys.ToArray();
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
                var runtimeResults = await dependencyInstaller.InstallAsync(entry, projectOption.IsChecked == true ? project : null, preparedPlan!,
                    controller.CommandHost ?? ((_, _) => throw new NotSupportedException("Terminal command hosting is unavailable.")),
                    new Progress<RtlTerminal.Tools.ToolOperationProgress>(p =>
                    {
                        if (closed || !running) return;
                        feedback.Report(p.Stage, entry.DisplayName, p.Download);
                        status.Text = UiText.Get(p.Stage) + (p.Download is { } download ? " · " + download.Bytes + (download.Total is { } total ? " / " + total : "") : "");
                        progressBar.IsIndeterminate = p.Download?.Percentage is null;
                        if (p.Download?.Percentage is { } percent) progressBar.Value = percent;
                    }), operationStop.Token, toolsOnly: ToolsOnly, allowManual: summary.Children.Contains(acceptIncomplete) && acceptIncomplete.IsChecked == true);
                await RefreshDependenciesAsync();
                if (ToolsOnly) { status.Text = UiText.Get("Selected tools verified. No skill files installed."); return; }
                var targets = chosen.Select(id => destinations[id]).ToArray();
                foreach (var result in await controller.InstallManyAsync(entry, targets, operationStop.Token)) if (result.Success) successful.Add(result.Target.AgentId + "|" + result.Target.Root);
                activity.Text = string.Join("\n", runtimeResults.Where(r => !r.Optional && r.State != SkillRequirementState.Passed)
                    .Select(r => r.Name + " · " + UiText.Get("Required to run") + " · " + UiText.Get(r.Detail)));
            }
            if (closed) return;
            foreach (var (id, toggle) in choices)
            {
                toggle.Child = Label((successful.Contains(id) ? "✓ " : "✕ ") + (uninstall ? removals.Single(r => r.InstallationId == id).AgentId : destinations[id].AgentName), 13, true);
                ((TextBlock)toggle.Child).SetResourceReference(TextBlock.ForegroundProperty, successful.Contains(id) ? "AiInstalledBadgeForegroundBrush" : "AiFailedBadgeForegroundBrush");
                toggle.Visibility = chosen.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
            }
            status.Text = operationStop.IsCancellationRequested ? UiText.Get("Cancelled") : chosen.All(successful.Contains) ? UiText.Get(uninstall ? "Managed skill removed" : "Skill installed — bytes verified") : UiText.Get(uninstall ? "Partial uninstall" : controller.Error ?? "Some installations could not be completed");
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
