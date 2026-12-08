using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace RtlTerminal.AI;

internal sealed class AgentsView : UserControl, IDisposable, System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public UiLanguage UiLocale => UiText.Current;
    private sealed class CaptionConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type type, object parameter, System.Globalization.CultureInfo culture) => UiText.Get((string)parameter);
        public object ConvertBack(object value, Type type, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
    private void Caption(DependencyObject target, DependencyProperty property, string key) =>
        System.Windows.Data.BindingOperations.SetBinding(target, property, new System.Windows.Data.Binding(nameof(UiLocale))
        { Source = this, Converter = new CaptionConverter(), ConverterParameter = key });
    private void LanguageChanged()
    {
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        PropertyChanged?.Invoke(this, new(nameof(UiLocale)));
        if (Content is not null) Draw();
    }
    private readonly AgentManager manager;
    private readonly TerminalCommandHost host;
    private readonly Func<Task>? openDoctor;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? detection;
    private readonly StackPanel cards = new();
    private readonly TextBlock updatesBanner = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private Button? environmentButton;
    private readonly Dictionary<string, AgentSnapshot> snapshots = new();
    private readonly Dictionary<string, string> chosen = new();
    private readonly Dictionary<string, AgentCardView> cardViews = new();
    private readonly Dictionary<string, ManualUpdateCheck> manualChecks = new();
    private readonly HashSet<string> checking = new();
    private readonly Dictionary<string, long> checkEpoch = new();
    private void ResetManualCheck(string key) { manualChecks.Remove(key); checkEpoch[key] = checkEpoch.GetValueOrDefault(key) + 1; }
    private readonly Dictionary<string, CancellationTokenSource> running = new();
    private readonly Dictionary<string, AgentOperation> operations = new();
    private string environment = "Windows";
    private bool disposed;
    private readonly string workingDirectory;
    private Task? refreshTask;
    private string? refreshingEnvironment;
    internal AgentsView(TerminalCommandHost host, string workingDirectory, AgentManager? manager = null, Func<Task>? openDoctor = null)
    {
        this.manager = manager ?? AgentManager.Shared;
        this.manager.Changed += ManagerChanged;
        Interlocked.Increment(ref AiActivity.Views);
        LanguageChanged();
        UiText.Changed += LanguageChanged;
        this.host = host; this.workingDirectory = workingDirectory; this.openDoctor = openDoctor;
        SetResourceReference(BackgroundProperty, "TerminalBackgroundBrush");
        SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        var panel = new StackPanel { Margin = new Thickness(12, 24, 12, 24), MaxWidth = 1050, HorizontalAlignment = HorizontalAlignment.Stretch };
        var titleRow = new DockPanel();
        var environments = Button("Windows", async () =>
        {
            var names = await Task.Run(() => WslProfiles.Discover(), lifetime.Token);
            var menu = new ContextMenu(); menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
            foreach (var name in new[] { "Windows" }.Concat(names))
            {
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = environment == name };
                item.Click += async (_, _) => await Boundary(async () => { environment = name; environmentButton!.Content = name; await RefreshAsync(); });
                menu.Items.Add(item);
            }
            menu.PlacementTarget = environmentButton; menu.IsOpen = true;
        });
        environmentButton = environments; DockPanel.SetDock(environments, Dock.Right); titleRow.Children.Add(environments);
        titleRow.Children.Add(Text("AI Agents", 26, true)); panel.Children.Add(titleRow);
        updatesBanner.SetResourceReference(ForegroundProperty, "AccentBrush"); panel.Children.Add(updatesBanner);
        panel.Children.Add(status); panel.Children.Add(cards);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Loaded += LoadedView;
        Unloaded += (_, _) => detection?.Cancel();
        foreach (var snapshot in this.manager.MemorySnapshot.Where(s => s.Environment == environment)) snapshots[snapshot.Id] = snapshot;
        Draw();
    }
    private int redrawQueued;
    private void ManagerChanged()
    {
        if (disposed || Interlocked.Exchange(ref redrawQueued, 1) != 0) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            Interlocked.Exchange(ref redrawQueued, 0);
            if (disposed) return;
            foreach (var snapshot in manager.MemorySnapshot.Where(s => s.Environment == environment)) snapshots[snapshot.Id] = snapshot;
            Draw();
        }));
    }
    private async void LoadedView(object sender, RoutedEventArgs e)
    { if (!disposed) await Boundary(() => RefreshAsync()); }
    private Task RefreshAsync(bool force = false)
    {
        // Coalesce repeated requests; environment changes cancel stale discovery first.
        if (!force && refreshingEnvironment == environment && refreshTask is { IsCompleted: false }) return refreshTask;
        refreshingEnvironment = environment;
        detection?.Cancel();
        return refreshTask = RefreshCoreAsync(force);
    }
    private async Task RefreshCoreAsync(bool force)
    {
        var local = new CancellationTokenSource(); detection = local;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(local.Token, lifetime.Token);
        var ct = linked.Token; var target = environment;
        try
        {
            if (force) foreach (var definition in AgentCatalog.All) ResetManualCheck(target + ":" + definition.Id);
            status.Text = UiText.Get("Detecting agents...");
            var cached = await Task.Run(() => manager.CachedAsync(target, ct), ct);
            ct.ThrowIfCancellationRequested();
            snapshots.Clear(); foreach (var s in cached) snapshots[s.Id] = s;
            Draw();
            // One probe at a time: avoids spawning multiple Node runtimes together.
            foreach (var definition in AgentCatalog.All)
            {
                var priorPath = chosen.GetValueOrDefault(definition.Id) ?? snapshots.GetValueOrDefault(definition.Id)?.Installations.FirstOrDefault()?.Path;
                var snapshot = await manager.DetectAsync(definition.Id, target, target == "Windows" ? priorPath : null, ct);
                ct.ThrowIfCancellationRequested(); snapshots[definition.Id] = snapshot; Draw();
            }
            if (!force) status.Text = UiText.Get("Checking for updates...");
            foreach (var definition in AgentCatalog.All)
            {
                ct.ThrowIfCancellationRequested();
                if (!force && snapshots.TryGetValue(definition.Id, out var installed) && installed.Installations.Any(i => i.Runnable))
                    await CheckUpdatesAsync(definition, target, ct);
            }
            status.Text = target + " · " + UiText.Get("Ready. Green means the executable was verified, not that authentication is configured.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Report(ex); }
        finally { if (ReferenceEquals(detection, local)) detection = null; local.Dispose(); }
    }
    private AgentInstallation? Selected(AgentDefinition definition, AgentSnapshot snapshot) =>
        snapshot.Installations.FirstOrDefault(i => i.Path == chosen.GetValueOrDefault(definition.Id)) ?? snapshot.Installations.FirstOrDefault(i => i.Runnable) ?? snapshot.Installations.FirstOrDefault();
    private async Task CheckUpdatesAsync(AgentDefinition definition, string target, CancellationToken ct, bool force = false)
    {
        var key = target + ":" + definition.Id;
        if (checking.Contains(key) || force && manualChecks.GetValueOrDefault(key) == ManualUpdateCheck.Checked) return;
        if (!snapshots.TryGetValue(definition.Id, out var before)) return;
        var installation = Selected(definition, before);
        var epoch = checkEpoch.GetValueOrDefault(key);
        checking.Add(key); if (force) manualChecks[key] = ManualUpdateCheck.Running; Draw();
        var started = DateTimeOffset.UtcNow;
        try
        {
            var latest = await Task.Run(() => manager.LatestAsync(definition, ct, force, installation), ct);
            ct.ThrowIfCancellationRequested();
            var metadata = (await Task.Run(() => manager.CachedAsync(target, ct), ct)).FirstOrDefault(s => s.Id == definition.Id);
            if (force && checkEpoch.GetValueOrDefault(key) == epoch) manualChecks[key] = metadata?.LatestChecked >= started ? ManualUpdateCheck.Checked : ManualUpdateCheck.Failed;
            if (disposed || target != environment || !snapshots.TryGetValue(definition.Id, out var snapshot)) return;
            snapshots[definition.Id] = snapshot with { LatestVersion = latest ?? snapshot.LatestVersion, LatestChecked = metadata?.LatestChecked, LatestSource = metadata?.LatestSource };
        }
        catch { if (force && checkEpoch.GetValueOrDefault(key) == epoch) manualChecks[key] = ManualUpdateCheck.Failed; throw; }
        finally { checking.Remove(key); if (!disposed) Draw(); }
    }
    private async Task RefreshInstallationAsync(AgentDefinition definition)
    {
        var target = environment; ResetManualCheck(target + ":" + definition.Id);
        var result = await manager.DetectAsync(definition.Id, target, chosen.GetValueOrDefault(definition.Id), lifetime.Token);
        if (!disposed && target == environment) { snapshots[definition.Id] = result; Draw(); }
    }
    private async Task LocateAsync(AgentDefinition definition)
    {
        if (environment != "Windows") throw new NotSupportedException("Use WSL detection for Linux executables.");
        var picker = new OpenFileDialog { Filter = "Executables|*.exe;*.cmd;*.bat", CheckFileExists = true };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        chosen[definition.Id] = picker.FileName;
        await RefreshInstallationAsync(definition);
    }
    private void Draw()
    {
        if (disposed) return;
        var updateCount = AgentCatalog.All.Count(d => snapshots.TryGetValue(d.Id, out var s) && Selected(d, s) is { } selected && AgentUpdates.Available(s, selected));
        updatesBanner.Text = UiText.Get("Update available") + " · " + updateCount;
        updatesBanner.Visibility = updateCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var definition in AgentCatalog.All)
        {
            var snapshot = snapshots.GetValueOrDefault(definition.Id) ?? new(definition.Id, environment, AgentState.Unknown, [], DateTimeOffset.MinValue);
            if (!cardViews.TryGetValue(definition.Id, out var card))
            {
                card = new AgentCardView(definition, Button,
                    action => PreviewAsync(definition, snapshots[definition.Id], Selected(definition, snapshots[definition.Id]), action),
                    () => RefreshInstallationAsync(definition), () => CheckUpdatesAsync(definition, environment, lifetime.Token, true),
                    () => LocateAsync(definition), path => { chosen[definition.Id] = path; ResetManualCheck(environment + ":" + definition.Id); Draw(); }, () => { if (running.TryGetValue(environment + ":" + definition.Id, out var job)) job.Cancel(); return Task.CompletedTask; });
                cardViews[definition.Id] = card; cards.Children.Add(card);
            }
            var key = environment + ":" + definition.Id;
            card.Update(snapshot, chosen.GetValueOrDefault(definition.Id), running.ContainsKey(key), operations.GetValueOrDefault(key), manualChecks.GetValueOrDefault(key), checking.Contains(key));
        }
    }
    private async Task PreviewAsync(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? selected, AgentAction action)
    {
        try { await PreviewCoreAsync(definition, snapshot, selected, action); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Report(ex);
            if (action is AgentAction.Install or AgentAction.Reinstall && !disposed)
                await ShowOperationFailureAsync(definition.Name, snapshot.Environment, ex.Message);
        }
    }

    private async Task PreviewCoreAsync(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? selected, AgentAction action)
    {
        // Explicit refresh before a mutation; cached paths never authorize a destructive action.
        var fresh = await manager.DetectAsync(definition.Id, snapshot.Environment, selected?.Path, lifetime.Token);
        var originalPath = selected?.Path;
        selected = fresh.Installations.FirstOrDefault(i => string.Equals(i.Path, originalPath, StringComparison.OrdinalIgnoreCase));
        if (action != AgentAction.Install && selected is null) throw new IOException("The selected installation no longer exists. Select an installation and try again.");
        if (action is AgentAction.Update or AgentAction.Uninstall) await AgentManager.ValidateUpdaterAsync(definition, selected, lifetime.Token);
        var npmPrefix = action != AgentAction.Doctor && selected?.Method == "npm" ? await AgentManager.NpmPrefixAsync(lifetime.Token) : null;
        var plan = await Task.Run(() => AgentManager.Plan(definition, fresh, selected, action, workingDirectory, npmPrefix), lifetime.Token);
        AgentSnapshot? verification = null;
        if (action != AgentAction.Doctor) plan = plan with
        {
            VerifiedTitle = (action == AgentAction.Uninstall ? "Removed: " : "Installed: ") + definition.Name,
            Verify = async ct =>
            {
                operations[snapshot.Environment + ":" + definition.Id] = AgentOperation.Verifying;
                if (!disposed) Draw();
                var installedPath = selected?.Path;
                if (plan.Method == "npm" && snapshot.Environment == "Windows" && action is AgentAction.Install or AgentAction.Reinstall)
                {
                    try
                    {
                        var actualPrefix = await AgentManager.NpmPrefixAsync(ct);
                        if (actualPrefix is not null)
                        {
                            var shim = Path.Combine(actualPrefix, definition.Command + ".cmd");
                            if (File.Exists(shim)) installedPath = shim;
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception ex) { Trace.TraceWarning("Post-install npm prefix: {0}", ex.GetType().Name); }
                }
                verification = await manager.DetectAsync(definition.Id, snapshot.Environment, installedPath, ct);
                if (action == AgentAction.Uninstall) return AgentRemoval.Verified(selected, verification);
                if (action == AgentAction.Update)
                {
                    var updated = verification.Installations.FirstOrDefault(i => i.Path == selected?.Path && i.Runnable);
                    return updated is not null && AgentUpdates.Compare(updated.Version, snapshot.LatestVersion) is >= 0;
                }
                return verification.State == AgentState.Installed;
            }
        };
        var preview = new StackPanel(); preview.Children.Add(Text(action + ": " + definition.Name, 20, true));
        if (action == AgentAction.Doctor)
            preview.Children.Add(Text(UiText.Get("Runs the agent's diagnostics. Review its output; completion does not mean all checks passed. No automatic fixes are requested."), 13));
        if (action == AgentAction.Uninstall)
            preview.Children.Add(Text(UiText.Get("Remove the selected installation? Settings and conversations will be preserved. Close running agent sessions first. Other installations are kept."), 13));
        preview.Children.Add(Text(plan.Method + " · " + plan.Environment + "\n" + plan.WorkingDirectory, 13));
        preview.Children.Add(new TextBox { Text = plan.Command, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 14, 0, 14), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = (Brush)FindResource("ChromeForegroundBrush") });
        var buttons = new WrapPanel();
        var dialog = new Window { Owner = Window.GetWindow(this), Title = UiText.Get("Run Command"), Width = 580, SizeToContent = SizeToContent.Height, MaxHeight = 500, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new Border { Child = preview, Padding = new Thickness(20) }, ResizeMode = ResizeMode.NoResize };
        dialog.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush"); dialog.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        dialog.SourceInitialized += (_, _) => WindowCaptionTheme.Apply(dialog);
        buttons.Children.Add(Button("Run Command", () => { dialog.DialogResult = true; return Task.CompletedTask; }));
        buttons.Children.Add(Button("Cancel", () => { dialog.DialogResult = false; return Task.CompletedTask; })); preview.Children.Add(buttons);
        if (dialog.ShowDialog() != true) return;
        var target = snapshot.Environment; var key = target + ":" + definition.Id;
        if (!manager.TryBegin(definition.Id, target)) throw new InvalidOperationException("An operation is already running for this agent.");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operations[key] = action switch { AgentAction.Install or AgentAction.Reinstall => AgentOperation.Installing,
            AgentAction.Update => AgentOperation.Updating, AgentAction.Uninstall => AgentOperation.Uninstalling, AgentAction.Doctor => AgentOperation.Diagnosing, _ => AgentOperation.Verifying };
        running[key] = cancellation; Draw();
        try
        {
            var result = await host(plan, cancellation.Token);
            if (action == AgentAction.Doctor)
            {
                operations[key] = result.Cancelled ? AgentOperation.Cancelled : result.ExitCode == 0 ? AgentOperation.Idle : AgentOperation.Failed;
                status.Text = AgentDoctor.ResultText(result);
                return;
            }
            var verified = verification ?? await manager.DetectAsync(definition.Id, target, selected?.Path, lifetime.Token);
            if (!disposed && environment == target) snapshots[definition.Id] = verified;
            var success = result.ExitCode == 0 && result.Verified == true && !result.Cancelled && (action == AgentAction.Uninstall ? AgentRemoval.Verified(selected, verified) : verified.State == AgentState.Installed);
            operations[key] = success ? AgentOperation.Idle : result.Cancelled ? AgentOperation.Cancelled : result.ExitCode == 0 ? AgentOperation.Unverified : AgentOperation.Failed;
            status.Text = success ? UiText.Get("Operation verified.") : result.Cancelled ? UiText.Get("Cancelled. Installation state was refreshed.") : result.ExitCode == 0 ? UiText.Get("Command completed successfully. Installation verification is pending; refresh the installation.") : UiText.Get("Operation failed or could not be verified. Review the terminal output.");
            if (!success && !result.Cancelled && action is AgentAction.Install or AgentAction.Reinstall && !disposed)
                await ShowOperationFailureAsync(definition.Name, target,
                    result.Error ?? ("Exit code: " + (result.ExitCode?.ToString() ?? "unknown") + ". Installation could not be verified. Review the live output in the operation terminal tab."), result.ExitCode == 0);
        }
        catch { operations[key] = cancellation.IsCancellationRequested ? AgentOperation.Cancelled : AgentOperation.Failed; throw; }
        finally { running.Remove(key); manager.End(definition.Id, target); if (!disposed) Draw(); }
    }
    internal async Task ShowOperationFailureAsync(string agent, string targetEnvironment, string error, bool verificationPending = false)
    {
        if (disposed) return;
        var owner = Window.GetWindow(this);
        var panel = new StackPanel();
        var heading = verificationPending ? "Installation verification pending" : "Agent installation failed";
        panel.Children.Add(Text(UiText.Get(heading), 20, true));
        panel.Children.Add(new TextBlock { Text = agent + " ? " + targetEnvironment, Margin = new Thickness(0, 5, 0, 12), FontSize = 13 });
        var details = new TextBox { Text = DoctorPrivacy.Sanitize(error), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10), BorderThickness = new Thickness(1) };
        details.SetResourceReference(BackgroundProperty, "ToolbarBrush"); details.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        details.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush"); panel.Children.Add(details);
        var help = Text(UiText.Get("Open AI Setup Doctor to check npm, Git, network access and other prerequisites, fix the reported issues, then retry installation."), 13);
        help.Margin = new Thickness(0, 12, 0, 14); panel.Children.Add(help);
        var dialog = new Window { Owner = owner?.IsVisible == true ? owner : null, Title = UiText.Get(heading),
            Width = 530, MaxHeight = 540, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new Border { Child = panel, Padding = new Thickness(20) } };
        dialog.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush"); dialog.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        dialog.SourceInitialized += (_, _) => WindowCaptionTheme.Apply(dialog);
        var buttons = new WrapPanel();
        var fix = Button("Fix problem", () => { dialog.DialogResult = true; return Task.CompletedTask; });
        fix.IsEnabled = openDoctor is not null;
        PrimaryActionButton.Apply(fix, pulse: true);
        buttons.Children.Add(fix);
        buttons.Children.Add(Button("Close", () => { dialog.DialogResult = false; return Task.CompletedTask; }));
        panel.Children.Add(buttons);
        if (dialog.ShowDialog() == true && openDoctor is not null && !disposed) await openDoctor();
    }

    private Button Button(string text, Func<Task> action)
    {
        var button = new Button { Content = UiText.Get(text), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 5), MinHeight = 30 };
        Caption(button, ContentControl.ContentProperty, text);
        button.Style = ActionStyle();
        button.SetResourceReference(BackgroundProperty, "ToolbarBrush"); button.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        button.Click += async (_, _) =>
        {
            using (new ButtonBusyScope(button))
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);
                await Boundary(action);
            }
            if (!disposed) Draw();
        };
        return button;
    }
    private TextBlock Text(string text, double size, bool bold = false)
    {
        var block = new TextBlock { FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        Caption(block, TextBlock.TextProperty, text); return block;
    }
    private static Style? actionStyle;
    private static Style ActionStyle()
    {
        if (actionStyle is not null) return actionStyle;
        var surface = new FrameworkElementFactory(typeof(Border), "Surface");
        surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        surface.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        surface.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        surface.SetResourceReference(Border.BorderBrushProperty, "FocusBrush");
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        label.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); surface.AppendChild(label);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = surface };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("MenuHighlightBrush"), "Surface")); template.Triggers.Add(hover);
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "Surface")); template.Triggers.Add(focus);
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(OpacityProperty, .45, "Surface")); template.Triggers.Add(disabled);
        actionStyle = new Style(typeof(Button)); actionStyle.Setters.Add(new Setter(TemplateProperty, template)); return actionStyle;
    }
    private async Task Boundary(Func<Task> action)
    { try { await action(); } catch (OperationCanceledException) { } catch (Exception ex) { Report(ex); } }
    private void Report(Exception ex)
    { System.Diagnostics.Trace.TraceWarning("AI view: {0}", ex.GetType().Name); if (!disposed) status.Text = ex is NotSupportedException or IOException or InvalidOperationException ? ex.Message : UiText.Get("AI Agents encountered an error. Refresh or reopen this tab."); }
    public void Dispose() { if (disposed) return; disposed = true; UiText.Changed -= LanguageChanged; manager.Changed -= ManagerChanged; lifetime.Cancel(); detection?.Cancel(); }
}
