using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RtlTerminal.AI;

internal enum ManualUpdateCheck { Ready, Running, Checked, Failed }
internal sealed class AgentCardView : Border
{
    private readonly AgentDefinition definition;
    private readonly TextBlock state = new(), versions = new(), path = new(), reason = new(), operation = new();
    private readonly ComboBox selector = new() { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 210, MaxWidth = 440, FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBox fullPath = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FlowDirection = FlowDirection.LeftToRight };
    private readonly Dictionary<AgentAction, Button> actions = new();
    private readonly Button check, cancel, more;
    private readonly Grid pathRow = new();
    private readonly TextBlock method = new();
    private AgentInstallation? selected;
    private bool updating;
    private string fingerprint = "";
    private sealed record Choice(string Path, string Label);
    internal AgentCardView(AgentDefinition definition, Func<string, Func<Task>, Button> button,
        Func<AgentAction, Task> run, Func<Task> refresh, Func<Task> checkUpdates, Func<Task> locate, Action<string> select, Func<Task> cancelOperation)
    {
        this.definition = definition;
        Loaded += (_, _) => Reveal();
        CornerRadius = new CornerRadius(10); BorderThickness = new Thickness(1); Padding = new Thickness(8, 12, 8, 12); Margin = new Thickness(0, 0, 0, 4);
        SetResourceReference(BackgroundProperty, "MenuBackgroundBrush"); SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush");
        var body = new StackPanel(); Child = body;
        var heading = new DockPanel();
        var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Border Badge(TextBlock label)
        {
            var badge = new Border { Child = label, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(6, 0, 0, 0) };
            badge.SetResourceReference(BackgroundProperty, "ToolbarBrush"); label.FontSize = 11; return badge;
        }
        badges.Children.Add(Badge(state)); badges.Children.Add(Badge(method)); DockPanel.SetDock(badges, Dock.Right); heading.Children.Add(badges);
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,2 L6,7 L1,12 M9,12 L16,12"), Width = 17, Height = 14, Stretch = Stretch.Uniform, StrokeThickness = 1.6, Margin = new Thickness(0, 0, 10, 0) };
        icon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "MutedForegroundBrush"); heading.Children.Add(icon);
        heading.Children.Add(new TextBlock { Text = definition.Name, FontSize = 17, FontWeight = FontWeights.SemiBold }); body.Children.Add(heading);
        var subtitle = new TextBlock { Text = definition.Publisher, FontSize = 12, Margin = new Thickness(0, 2, 0, 4) };
        subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush"); body.Children.Add(subtitle);
        state.FontWeight = FontWeights.SemiBold;
        versions.Margin = new Thickness(0, 2, 0, 4); body.Children.Add(versions);
        pathRow.Margin = new Thickness(0, 0, 0, 4); pathRow.FlowDirection = FlowDirection.LeftToRight;
        pathRow.ColumnDefinitions.Add(new ColumnDefinition()); pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        path.TextTrimming = TextTrimming.CharacterEllipsis; path.FontFamily = new FontFamily("Consolas"); path.FontSize = 12; path.VerticalAlignment = VerticalAlignment.Center;
        path.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush"); pathRow.Children.Add(fullPath);
        fullPath.PreviewMouseWheel += (_, e) => ForwardWheel(fullPath, e);
        var copy = button("Copy path", () => { if (selected is not null) Clipboard.SetText(selected.Path); return Task.CompletedTask; });
        Grid.SetColumn(copy, 1); pathRow.Children.Add(copy); 
        selector.DisplayMemberPath = nameof(Choice.Label); selector.Margin = new Thickness(0, 0, 0, 4);
        selector.SelectionChanged += (_, _) => { if (!updating && selector.SelectedItem is Choice choice) select(choice.Path); };
        selector.PreviewMouseWheel += (_, e) => { if (!selector.IsDropDownOpen) ForwardWheel(selector, e); };
        body.Children.Add(selector);
        reason.TextWrapping = TextWrapping.Wrap; reason.FontSize = 12; reason.Margin = new Thickness(0, 0, 0, 4);
        reason.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush"); body.Children.Add(reason); body.Children.Add(operation);
        var primary = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var action in new[] { AgentAction.Install, AgentAction.Update })
        { var control = button(action.ToString(), () => run(action)); actions[action] = control; primary.Children.Add(control); }
        cancel = button("Cancel", cancelOperation); primary.Children.Add(cancel);
        check = button("Check updates", checkUpdates); primary.Children.Add(check);
        more = button("More", () => Task.CompletedTask);
        var menu = new ContextMenu(); menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle"); more.ContextMenu = menu;
        foreach (var action in new[] { AgentAction.Doctor, AgentAction.Reinstall, AgentAction.Uninstall })
        {
            var proxy = button(action.ToString(), () => run(action)); actions[action] = proxy;
            var item = new MenuItem { Header = UiText.Get(action.ToString()) };
            item.SetBinding(HeaderedItemsControl.HeaderProperty, new System.Windows.Data.Binding(nameof(ContentControl.Content)) { Source = proxy });
            item.ToolTip = UiText.Get(action == AgentAction.Doctor ? "Run the agent's own diagnostics in a terminal tab." : "Removal requires a verified installation method. Reinstall is supported for npm installations only.");
            ToolTipService.SetShowOnDisabled(item, true);
            item.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(IsEnabled)) { Source = proxy });
            if (action == AgentAction.Doctor) item.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = proxy });
            item.Click += (_, _) => proxy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); menu.Items.Add(item);
        }
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.IsOpen = true; }; primary.Children.Add(more);
        var actionScroller = new ScrollViewer { Content = primary, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        actionScroller.PreviewMouseWheel += (_, e) => ForwardWheel(actionScroller, e);
        body.Children.Add(actionScroller);
        var details = new StackPanel();
        details.Children.Add(pathRow);
        details.Children.Add(new TextBlock { Text = UiText.Get(definition.Description), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        fullPath.SetResourceReference(Control.ForegroundProperty, "ChromeForegroundBrush");
        details.Children.Add(new TextBlock { Text = definition.Prerequisites, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) });
        var links = new WrapPanel();
        foreach (var (label, url) in new[] { ("Website", definition.Website), ("Documentation", definition.Docs), ("Repository", definition.Repository) })
            if (!string.IsNullOrEmpty(url)) links.Children.Add(button(label, () => { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); return Task.CompletedTask; }));
        links.Children.Add(button("Locate executable", locate)); details.Children.Add(links);
        var expander = new Expander { Header = UiText.Get("Details"), Content = details, Margin = new Thickness(0, 4, 0, 0) };
        expander.SetResourceReference(Control.ForegroundProperty, "ChromeForegroundBrush"); body.Children.Add(expander);
    }
    internal void Update(AgentSnapshot snapshot, string? chosen, bool busy, AgentOperation job, ManualUpdateCheck manual, bool checking)
    {
        selected = snapshot.Installations.FirstOrDefault(i => i.Path == chosen) ?? snapshot.Installations.FirstOrDefault(i => i.Runnable) ?? snapshot.Installations.FirstOrDefault();
        var available = selected is not null && AgentUpdates.Available(snapshot, selected);
        state.Text = UiText.Get(available ? "Update available" : selected?.Runnable == true ? "Installed" : snapshot.State == AgentState.NotInstalled ? "Not installed" : snapshot.State.ToString());
        var badgeKind = available ? "AiUpdateBadge" : selected?.Runnable == true ? "AiInstalledBadge" : snapshot.State == AgentState.NotInstalled ? "AiAbsentBadge" : null;
        state.SetResourceReference(TextBlock.ForegroundProperty, badgeKind is null ? "ChromeForegroundBrush" : badgeKind + "ForegroundBrush");
        ((Border)state.Parent).SetResourceReference(BackgroundProperty, badgeKind is null ? "ToolbarBrush" : badgeKind + "Brush");
        method.Text = selected?.Method ?? UiText.Get("Unknown");
        versions.Text = VersionText(snapshot, selected);
        versions.Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        ((Border)method.Parent).Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        pathRow.Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        path.Text = CompactPath(selected?.Path ?? ""); path.ToolTip = selected?.Path; fullPath.Text = selected?.Path ?? "";
        updating = true;
        try
        {
            var next = string.Join("|", snapshot.Installations.Select(i => i.Path + i.Version + i.Method));
            if (next != fingerprint) { selector.ItemsSource = snapshot.Installations.Select((i, index) => new Choice(i.Path, $"{i.Method} · {i.Version ?? "?"} ({index + 1})")).ToArray(); fingerprint = next; }
            selector.SelectedItem = selector.Items.Cast<Choice>().FirstOrDefault(c => c.Path == selected?.Path);
            selector.Visibility = snapshot.Installations.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { updating = false; }
        reason.Text = UiText.Get(AgentUpdates.UpdateReason(definition, snapshot, selected) ?? snapshot.Diagnostic ?? "");
        reason.Visibility = string.IsNullOrEmpty(reason.Text) ? Visibility.Collapsed : Visibility.Visible;
        operation.Text = job == AgentOperation.Idle ? "" : UiText.Get(job.ToString());
        operation.Visibility = job == AgentOperation.Idle ? Visibility.Collapsed : Visibility.Visible;
        foreach (var (action, control) in actions)
        {
            control.IsEnabled = !busy && AgentUpdates.Supports(definition, snapshot, selected, action);
            control.Visibility = action == AgentAction.Install ? snapshot.State == AgentState.NotInstalled ? Visibility.Visible : Visibility.Collapsed : selected is null || action == AgentAction.Doctor && !AgentDoctor.Supports(definition, selected) ? Visibility.Collapsed : Visibility.Visible;
        }
        check.Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        more.Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        check.IsEnabled = !checking && manual != ManualUpdateCheck.Checked;
        check.SetCurrentValue(ContentControl.ContentProperty, UiText.Get(checking ? "Checking for updates..." : manual == ManualUpdateCheck.Checked ? "Checked" : manual == ManualUpdateCheck.Failed ? "Retry" : "Check updates"));
    }
    private bool revealed;
    internal static void ForwardWheel(DependencyObject source, MouseWheelEventArgs e)
    {
        for (var parent = VisualTreeHelper.GetParent(source); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is not ScrollViewer outer || outer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) continue;
            e.Handled = true;
            outer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = Mouse.MouseWheelEvent, Source = outer });
            return;
        }
    }
    internal static string VersionText(AgentSnapshot snapshot, AgentInstallation? selected) =>
        (selected?.Version ?? UiText.Get("Version unavailable")) + (selected?.VersionFromPackage == true ? " (package)" : "") +
        (AgentUpdates.Available(snapshot, selected) ? "  →  " + snapshot.LatestVersion : "");
    private void Reveal()
    {
        if (revealed) return;
        revealed = true;
        if (!SystemParameters.ClientAreaAnimation) return;
        var delay = TimeSpan.FromMilliseconds(Math.Clamp(Array.IndexOf(AgentCatalog.All, definition) * 25, 0, 100));
        var duration = TimeSpan.FromMilliseconds(160);
        var shift = new TranslateTransform(); RenderTransform = shift;
        BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration) { BeginTime = delay });
        shift.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(6, 0, duration)
        { BeginTime = delay, EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
    }
    internal static string CompactPath(string value) => value.Length > 66 ? value[..26] + " … " + value[^36..] : value;
}
