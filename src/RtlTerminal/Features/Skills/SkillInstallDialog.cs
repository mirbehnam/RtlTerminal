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
    private bool running, finished, closed;
    private SkillInstallRecord[] removals = [];
    internal SkillInstallDialog(SkillLibraryController controller, SkillEntry entry, string? project, ResourceDictionary styles, bool uninstall = false, Func<Task>? loadAgents = null)
    {
        this.controller = controller; this.entry = entry; this.project = project; this.uninstall = uninstall;
        Title = UiText.Get(uninstall ? "Uninstall skill" : "Install skill"); Width = 480; SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 60); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; ShowInTaskbar = false; Background = Brushes.Transparent;
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        Resources.MergedDictionaries.Add(styles); SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        var frame = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(22), Margin = new Thickness(10), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = .22 } };
        frame.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush"); frame.SetResourceReference(Border.BorderBrushProperty, "ToolbarBorderBrush");
        var body = new StackPanel(); frame.Child = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Content = frame;
        body.Children.Add(Label(Title, 21, true)); body.Children.Add(Label(entry.DisplayName, 15, true));
        if (!uninstall)
        {
            var scope = new UniformGrid { Columns = 2, Margin = new Thickness(0, 14, 0, 10) };
            foreach (var radio in new[] { projectOption, globalOption }) { radio.Style = ScopeStyle(); scope.Children.Add(radio); }
            projectOption.IsEnabled = project is not null && controller.ProjectTarget("claude", project) is not null;
            projectOption.ToolTip = projectOption.IsEnabled ? project : UiText.Get("Open Skill Library from a Windows project terminal to use this option");
            projectOption.IsChecked = projectOption.IsEnabled; globalOption.IsChecked = !projectOption.IsEnabled;
            projectOption.Checked += (_, _) => BuildRows(); globalOption.Checked += (_, _) => BuildRows(); body.Children.Add(scope);
        }
        destination.FontSize = 11; destination.TextWrapping = TextWrapping.Wrap; destination.Margin = new Thickness(0, 0, 0, 10); body.Children.Add(destination);
        body.Children.Add(rows);
        if (!uninstall)
        {
            var license = entry.Data.GetProperty("license");
            var review = Label(license.Text("spdx") + " · " + UiText.Get(entry.Data.GetProperty("security").Text("reviewStatus")), 11);
            review.ToolTip = license.Text("notes"); review.Margin = new Thickness(0, 12, 0, 4); body.Children.Add(review);
            body.Children.Add(Label("Files only — scripts and dependencies will not run", 11));
        }
        status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 10); body.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        action.Content = UiText.Get(uninstall ? "Uninstall" : "Install");
        action.SetResourceReference(ForegroundProperty, uninstall ? "AiFailedBadgeForegroundBrush" : "AccentBrush");
        buttons.Children.Add(close); buttons.Children.Add(action); body.Children.Add(buttons);
        action.Click += Execute_Click; close.Click += (_, _) => Close();
        Closing += (_, e) => { if (running) e.Cancel = true; }; Closed += (_, _) => closed = true;
        Loaded += async (_, _) =>
        {
            try { if (!uninstall) await (loadAgents?.Invoke() ?? controller.CheckAgentsAsync()); if (!closed) BuildRows(); }
            catch (Exception ex) { if (!closed) { status.Text = ex.Message; action.IsEnabled = false; } }
        };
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
            foreach (var candidate in controller.Targets.OrderBy(t => t.AgentName))
            {
                var target = global ? candidate : project is null ? null : controller.ProjectTarget(candidate.AgentId, project);
                if (target is null) continue;
                if (!global && selectedProject is null) selectedProject = target.AgentId;
                Add(target.AgentId, target.AgentName, Path.Combine(target.Root, entry.Name), global ? selectedGlobal.Contains(target.AgentId) : selectedProject == target.AgentId, !global,
                    entry.Compatibility(target.AgentId) != "incompatible");
            }
            destination.Text = global ? UiText.Get("Available in all projects for the selected agents") : project;
        }
        status.Text = choices.Count == 0 ? UiText.Get("No supported installed agents were found") : UiText.Get("Choose where to install this skill");
        UpdateAction();
    }
    private void Add(string id, string name, string path, bool selected, bool radio, bool supported = true)
    {
        var body = new StackPanel(); body.Children.Add(Label(name, 13, true));
        ToggleButton toggle = radio ? new RadioButton { GroupName = "ProjectAgent" } : new CheckBox();
        toggle.Content = body; toggle.IsChecked = selected; toggle.IsEnabled = supported; toggle.Margin = new Thickness(0, 4, 0, 5); toggle.VerticalContentAlignment = VerticalAlignment.Center;
        toggle.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); toggle.ToolTip = supported ? path : UiText.Get("incompatible");
        choices[id] = toggle; rows.Children.Add(toggle);
        toggle.Checked += (_, _) => { if (radio) selectedProject = id; else selectedGlobal.Add(id); UpdateAction(); };
        toggle.Unchecked += (_, _) => { if (!radio) selectedGlobal.Remove(id); UpdateAction(); };
    }
    private void UpdateAction() => action.IsEnabled = !running && choices.Any(c => c.Value.IsChecked == true && c.Value.IsEnabled);
    private async void Execute_Click(object sender, RoutedEventArgs e)
    {
        if (finished) { Close(); return; }
        running = true; action.IsEnabled = close.IsEnabled = projectOption.IsEnabled = globalOption.IsEnabled = false;
        var chosen = choices.Where(c => c.Value.IsChecked == true && c.Value.IsEnabled).Select(c => c.Key).ToArray();
        foreach (var toggle in choices.Values) toggle.IsEnabled = false;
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
                var targets = chosen.Select(id => globalOption.IsChecked == true ? controller.Targets.Single(t => t.AgentId == id) : controller.ProjectTarget(id, project!)!).ToArray();
                foreach (var result in await controller.InstallManyAsync(entry, targets)) if (result.Success) successful.Add(result.Target.AgentId);
            }
            if (closed) return;
            foreach (var (id, toggle) in choices)
            {
                toggle.Content = Label((successful.Contains(id) ? "✓ " : "✕ ") + (uninstall ? removals.Single(r => r.InstallationId == id).AgentId : controller.Targets.First(t => t.AgentId == id).AgentName), 13, true);
                ((TextBlock)toggle.Content).SetResourceReference(TextBlock.ForegroundProperty, successful.Contains(id) ? "AiInstalledBadgeForegroundBrush" : "AiFailedBadgeForegroundBrush");
                toggle.Visibility = chosen.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
            }
            status.Text = chosen.All(successful.Contains) ? UiText.Get(uninstall ? "Managed skill removed" : "Skill installed — bytes verified") : UiText.Get(controller.Error ?? "Some installations could not be completed");
        }
        catch (Exception ex) { if (!closed) status.Text = ex.Message; }
        finally
        {
            running = false; finished = true; busy.Dispose();
            if (!closed) { action.Content = UiText.Get("OK"); action.IsEnabled = close.IsEnabled = true; close.Visibility = Visibility.Collapsed; }
        }
    }
}
