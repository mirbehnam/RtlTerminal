using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RtlTerminal.AI;

namespace RtlTerminal.Skills;

internal partial class SkillLibraryView : UserControl, IDisposable
{
    private readonly SkillLibraryController controller;
    private readonly ToastPresenter toast = new();
    private readonly Func<Task>? openDoctor;
    private string? projectDirectory;
    private readonly Dictionary<string, double> scrollPositions = [];
    private string section = "Discover", query = "";
    private string? category, publisher, agent, compatibility;
    private bool featuredOnly, deprecated, disposed, rebuilding;
    private int page;
    private SkillEntry? detail;
    private JsonElement? pack;
    private readonly Dictionary<string, bool> packBadgeStates = [];
    private readonly Dictionary<string, Task<bool>> packBadgeChecks = [];
    private SkillCatalog? renderedCatalog;
    private long renderedPackStatusVersion;
    private SkillTarget[]? renderedTargets;
    private SkillInstallRecord[]? renderedInstalled;
    private readonly List<Button> mutationButtons = [];
    private readonly Dictionary<string, Button> navigation = [];
    internal SkillLibraryView(SkillLibraryController? controller = null, Func<Task>? openDoctor = null, string? projectDirectory = null, TerminalCommandHost? commandHost = null)
    {
        Interlocked.Increment(ref SkillActivity.Views);
        this.controller = controller ?? new(); this.openDoctor = openDoctor;
        if (commandHost is not null) this.controller.CommandHost = (plan, ct) =>
        {
            var background = plan with { StartInBackground = true, CloseOnVerifiedSuccess = true, ActivateOnFailure = true };
            return Dispatcher.CheckAccess() ? commandHost(background, ct) : Dispatcher.InvokeAsync(() => commandHost(background, ct)).Task.Unwrap();
        };
        this.projectDirectory = projectDirectory;
        this.controller.MaintenanceProject = projectDirectory;
        InitializeComponent(); Grid.SetRowSpan(toast, 4); Root.Children.Add(toast);
        AutomationProperties.SetLiveSetting(StatusText, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(ErrorText, AutomationLiveSetting.Polite);
        this.controller.Changed += Changed; UiText.Changed += LanguageChanged;
        LanguageChanged(); Loaded += FirstLoaded;
    }
    internal void SetProjectDirectory(string? directory) { projectDirectory = directory; controller.MaintenanceProject = directory; Render(); }
    private async Task OpenDetailAsync(SkillEntry entry)
    {
        detail = entry; Render(); Scroll.ScrollToTop();
        await controller.CheckRequirementsAsync(entry, projectDirectory);
        if (!disposed && ReferenceEquals(detail, entry)) Render();
    }
    private SkillInstallDialog? activeInstallDialog;
    private SkillPackInstallDialog? activePackDialog;
    private TabOwnedDialog? activeDialogScope;
    private async Task ShowTabDialogAsync(Window dialog)
    {
        using var scope = new TabOwnedDialog(this, dialog); activeDialogScope = scope;
        try { await scope.ShowAsync(); }
        finally { if (ReferenceEquals(activeDialogScope, scope)) activeDialogScope = null; }
    }
    private async Task OpenPackDialogAsync(JsonElement pack)
    {
        if (activePackDialog is not null) { activePackDialog.Activate(); return; }
        if (activeInstallDialog is not null) { activeInstallDialog.Activate(); return; }
        var dialog = new SkillPackInstallDialog(controller, pack.Text("id"), pack.Text("name"), projectDirectory, Resources)
            { Owner = Window.GetWindow(this) };
        activePackDialog = dialog;
        try { await ShowTabDialogAsync(dialog); }
        finally { activePackDialog = null; if (!disposed) Render(); }
    }

    private Button InstallPackAction(JsonElement pack)
    {
        var action = Action("Install pack", () => OpenPackDialogAsync(pack));
        AutomationProperties.SetAutomationId(action, "InstallPack-" + pack.Text("id"));
        action.SetResourceReference(ForegroundProperty, "AccentBrush");
        action.IsEnabled = !controller.Mutating && (!controller.Busy || controller.CheckingStatistics);
        mutationButtons.Add(action); return action;
    }

    private async Task OpenInstallDialogAsync(SkillEntry entry)
    {
        if (activePackDialog is not null) { activePackDialog.Activate(); return; }
        if (activeInstallDialog is not null) { activeInstallDialog.Activate(); return; }
        var dialog = new SkillInstallDialog(controller, entry, projectDirectory, Resources) { Owner = Window.GetWindow(this) };
        activeInstallDialog = dialog;
        try { await ShowTabDialogAsync(dialog); }
        finally { activeInstallDialog = null; if (!disposed) Render(); }
    }
    private async Task OpenUninstallDialogAsync(SkillEntry entry)
    {
        if (activePackDialog is not null) { activePackDialog.Activate(); return; }
        if (activeInstallDialog is not null) { activeInstallDialog.Activate(); return; }
        var dialog = new SkillInstallDialog(controller, entry, projectDirectory, Resources, uninstall: true) { Owner = Window.GetWindow(this) };
        activeInstallDialog = dialog;
        try { await ShowTabDialogAsync(dialog); }
        finally { activeInstallDialog = null; if (!disposed) Render(); }
    }
    private async void FirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= FirstLoaded;
        await Dispatcher.Yield(DispatcherPriority.Background); // Render the shell before disk/network work.
        if (!disposed) await controller.LoadAsync();
    }
    private void LanguageChanged()
    {
        if (disposed) return;
        FlowDirection = UiText.Current == UiLanguage.English ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        Navigation.Children.Clear(); navigation.Clear();
        foreach (var name in new[] { "Discover", "Packs", "Installed", "Updates", "Sources" })
        {
            var button = Action(name, () => SelectAsync(name));
            button.Background = Brushes.Transparent; button.Padding = new Thickness(12, 8, 12, 8);
            navigation[name] = button; Navigation.Children.Add(button);
        }
        Render(); Changed();
    }
    private async Task SelectAsync(string next)
    {
        scrollPositions[section] = Scroll.VerticalOffset;
        section = next; detail = null; pack = null; page = 0;
        if (next is "Installed" or "Updates") await controller.ReadInstalledAsync();
        Render(); Scroll.ScrollToVerticalOffset(scrollPositions.GetValueOrDefault(next));
    }
    private void Changed()
    {
        if (disposed) return;
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.BeginInvoke(Changed); return; }
        RefreshButton.IsEnabled = !controller.Busy;
        RefreshButton.Content = UiText.Get(controller.Busy ? "Refreshing..." : "Refresh Catalog");
        Loading.Visibility = controller.Busy || controller.Mutating ? Visibility.Visible : Visibility.Collapsed;
        ErrorBanner.Visibility = controller.Error is null ? Visibility.Collapsed : Visibility.Visible;
        ErrorText.Text = UiText.Get(controller.Error ?? "");
        ErrorBanner.ToolTip = controller.LastErrorAt?.ToLocalTime().ToString("g");
        CancelLoadingButton.Visibility = controller.CanCancelRefresh ? Visibility.Visible : Visibility.Collapsed;
        var catalog = controller.Catalog;
        StatusText.Text = UiText.Get(controller.Status) + (catalog is null ? "" : "  ·  " + catalog.Version + "  ·  " + UiText.Get("Last checked") + " " + catalog.Bundle.LastChecked.ToLocalTime().ToString("g")) +
            (controller.Progress is null ? "" : "  ·  " + controller.Progress);
        if (controller.RepositoryStats is not null && controller.StatisticsError is not null)
            StatusText.Text += "  ·  " + UiText.Get("Showing cached repository statistics");
        foreach (var button in mutationButtons) button.IsEnabled = !controller.Mutating && (!controller.Busy || controller.CheckingStatistics);
        if (catalog is null || renderedCatalog?.ContentId != catalog.ContentId || !ReferenceEquals(renderedInstalled, controller.Installed) || !ReferenceEquals(renderedTargets, controller.Targets) || !ReferenceEquals(renderedStats, controller.RepositoryStats) || renderedPackStatusVersion != controller.PackStatusVersion) Render();
    }
    private void Render()
    {
        if (disposed || rebuilding) return; rebuilding = true;
        try
        {
            if (renderedCatalog?.ContentId != controller.Catalog?.ContentId) { detail = null; pack = null; }
            renderedCatalog = controller.Catalog; renderedInstalled = controller.Installed; renderedTargets = controller.Targets;
            renderedPackStatusVersion = controller.PackStatusVersion;
            renderedStats = controller.RepositoryStats;
            Body.Children.Clear(); mutationButtons.Clear();
            foreach (var (name, button) in navigation)
            { button.SetResourceReference(ForegroundProperty, section == name ? "AccentBrush" : "MutedForegroundBrush"); button.SetResourceReference(BorderBrushProperty, "AccentBrush"); button.FontWeight = section == name ? FontWeights.SemiBold : FontWeights.Normal; button.BorderThickness = new Thickness(0, 0, 0, section == name ? 2 : 0); }
            if (detail is not null) { RenderDetail(detail); return; }
            if (section is "Installed" or "Updates") { RenderInstalled(); return; }
            if (controller.Catalog is null)
            {
                Body.Children.Add(Text(controller.Status == "Cancelled" ? "Cancelled" : controller.Error is null ? "Loading skill catalog..." : "Catalog unavailable", 18, true));
                if (controller.Error is null && controller.Status != "Cancelled")
                {
                    var skeleton = new AdaptiveSkillPanel();
                    for (var i = 0; i < 6; i++) skeleton.Children.Add(Card(new Border { Height = 140, Opacity = .3 }));
                    Body.Children.Add(skeleton);
                }
                else Body.Children.Add(Action("Retry", controller.RefreshAsync));
                return;
            }
            switch (section)
            {
                case "Discover": RenderDiscover(); break;
                case "Packs": RenderPacks(); break;
                case "Sources": RenderSources(); break;
            }
        }
        finally { rebuilding = false; }
    }
    private void RenderDiscover()
    {
        var searchHost = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        var input = new TextBox { Text = query, MinHeight = 38, Padding = new Thickness(12, 9, 38, 9) };
        AutomationProperties.SetName(input, UiText.Get("Search skills, publishers, tags"));
        var hint = Text("Search skills, publishers, tags", 13); hint.IsHitTestVisible = false; hint.Margin = new Thickness(13, 10, 40, 0);
        hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var clear = Action("×", () => { input.Clear(); input.Focus(); return Task.CompletedTask; });
        clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Background = Brushes.Transparent; clear.Visibility = query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        clear.ToolTip = UiText.Get("Clear search"); AutomationProperties.SetName(clear, UiText.Get("Clear search"));
        searchHost.Children.Add(input); searchHost.Children.Add(hint); searchHost.Children.Add(clear); Body.Children.Add(searchHost);
        var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) }; Body.Children.Add(filters);
        Filter(filters, category is null ? "All Categories" : controller.Catalog!.Categories.First(c => c.Text("id") == category).Text("name"),
            controller.Catalog!.Categories.Select(c => (c.Text("id"), c.Text("name"))), category, value => category = value);
        Filter(filters, publisher is null ? "All Publishers" : controller.Catalog.Skills.First(s => s.PublisherId == publisher).Publisher,
            controller.Catalog.Skills.DistinctBy(s => s.PublisherId).Select(s => (s.PublisherId, s.Publisher)), publisher, value => publisher = value);
        Filter(filters, agent is null ? "Agent compatibility" : AgentCatalog.All.First(a => a.Id == agent).Name,
            AgentCatalog.All.Select(a => (a.Id, a.Name)), agent, value => agent = value);
        Filter(filters, compatibility ?? "Any compatibility", new[] { "compatible", "verified", "incompatible", "unknown" }.Select(s => (s, s)), compatibility, value => compatibility = value);
        Toggle(filters, "Featured only", featuredOnly, value => featuredOnly = value);
        Toggle(filters, "Show deprecated", deprecated, value => deprecated = value);
        SortControl(filters);
        filters.Children.Add(Action("Reset filters", () => { category = publisher = agent = compatibility = null; featuredOnly = deprecated = false; sorting = SkillSort.MostForked; query = ""; page = 0; Render(); return Task.CompletedTask; }));
        var results = new StackPanel(); Body.Children.Add(results);
        void Results()
        {
            results.Children.Clear();
            using var span = StartupPerformance.Measure("Skills.LocalSearch");
            var all = SkillOrdering.Apply(controller.Catalog.Search(query, category, publisher, agent, compatibility, featuredOnly, deprecated), sorting, controller.RepositoryStats).ToArray();
            if (query == "" && category is null && publisher is null && agent is null && compatibility is null && !featuredOnly && !deprecated)
            {
                if (controller.Catalog.Packs.Length > 0)
                {
                    var packHeader = new DockPanel();
                    var more = Action("More", () => SelectAsync("Packs"));
                    more.HorizontalAlignment = HorizontalAlignment.Right;
                    more.VerticalAlignment = VerticalAlignment.Center;
                    AutomationProperties.SetAutomationId(more, "SkillPacksMore");
                    DockPanel.SetDock(more, Dock.Right); packHeader.Children.Add(more);
                    packHeader.Children.Add(Heading("Skill Packs")); results.Children.Add(packHeader);
                    var packs = new AdaptiveSkillPanel();
                    foreach (var item in OrderedPacks().Take(8)) packs.Children.Add(PackCard(item));
                    var packShelf = HorizontalShelf(packs, horizontalWheel: true);
                    AutomationProperties.SetAutomationId(packShelf, "SkillPacksShelf"); results.Children.Add(packShelf);
                }
                results.Children.Add(Heading("Featured Skills")); results.Children.Add(SkillShelf(all.Where(s => s.Featured).Take(8)));
            }
            results.Children.Add(Heading(query.Length == 0 ? "All Skills" : "Search results", all.Length.ToString()));
            if (all.Length == 0) results.Children.Add(Text("No skills match your filters", 15));
            results.Children.Add(SkillGrid(all.Skip(page * 24).Take(24)));
            if (all.Length > 24)
            {
                var pages = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                var previous = Action("Previous", () => { page--; Results(); Scroll.ScrollToTop(); return Task.CompletedTask; }); previous.IsEnabled = page > 0;
                var next = Action("Next", () => { page++; Results(); Scroll.ScrollToTop(); return Task.CompletedTask; }); next.IsEnabled = (page + 1) * 24 < all.Length;
                pages.Children.Add(previous); pages.Children.Add(Text($"{page + 1} / {(all.Length + 23) / 24}", 12)); pages.Children.Add(next); results.Children.Add(pages);
            }
        }
        input.TextChanged += (_, _) => { query = input.Text; page = 0; hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed; clear.Visibility = query.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Results(); };
        Results();
    }
    private void Filter(Panel parent, string label, IEnumerable<(string Id, string Name)> options, string? selected, Action<string?> select)
    {
        Button? button = null;
        button = Action(label, () =>
        {
            var menu = new ContextMenu(); menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
            void Add(string? value, string name)
            {
                var item = new MenuItem { Header = UiText.Get(name), IsCheckable = true, IsChecked = value == selected };
                item.Click += (_, _) => { select(value); page = 0; Render(); }; menu.Items.Add(item);
            }
            Add(null, "All"); foreach (var option in options) Add(option.Id, option.Name);
            menu.PlacementTarget = button; menu.IsOpen = true; return Task.CompletedTask;
        });
        button.Margin = new Thickness(0, 0, 6, 6); parent.Children.Add(button);
    }
    private void Toggle(Panel host, string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = UiText.Get(label), IsChecked = value, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 12, 6) };
        box.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
        box.Click += (_, _) => { set(box.IsChecked == true); page = 0; Render(); }; host.Children.Add(box);
    }
    private ScrollViewer SkillShelf(IEnumerable<SkillEntry> entries)
    {
        return HorizontalShelf(SkillGrid(entries));
    }
    private ScrollViewer HorizontalShelf(Panel cards, bool horizontalWheel = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        while (cards.Children.Count > 0)
        {
            var card = (FrameworkElement)cards.Children[0]; cards.Children.RemoveAt(0);
            card.Width = 280; row.Children.Add(card);
        }
        var shelf = new ScrollViewer { Content = row, HorizontalScrollBarVisibility = horizontalWheel ? ScrollBarVisibility.Visible : ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 8),
            FlowDirection = FlowDirection };
        shelf.PreviewMouseWheel += (_, e) =>
        {
            if ((horizontalWheel && shelf.ScrollableWidth > 0) || (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0)
                shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta);
            else Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta);
            e.Handled = true;
        };
        return shelf;
    }
    private AdaptiveSkillPanel SkillGrid(IEnumerable<SkillEntry> entries)
    {
        var grid = new AdaptiveSkillPanel();
        foreach (var entry in entries)
        {
            var content = new Grid { Height = 174 };
            content.RowDefinitions.Add(new() { Height = GridLength.Auto }); content.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); content.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var top = new DockPanel(); var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2,2 L14,2 14,17 2,17 Z M5,6 L11,6 M5,10 L11,10"), StrokeThickness = 1.4, Width = 16, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 7, 0) };
            icon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "AccentBrush"); top.Children.Add(icon);
            if (entry.LocalProfile is { Reviewed: true } profile)
            {
                var price = Text(profile.Pricing == "free" ? "Free" : "Hybrid", 11, true);
                price.Margin = new Thickness(0);
                price.SetResourceReference(TextBlock.ForegroundProperty, profile.Pricing == "free" ? "AiInstalledBadgeForegroundBrush" : "AccentBrush");
                var badge = new Border { Child = price, CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 2),
                    ToolTip = UiText.Get("Reviewed scope only. Local execution unavailable.") };
                badge.SetResourceReference(BackgroundProperty, "ToolbarBorderBrush");
                DockPanel.SetDock(badge, Dock.Right); top.Children.Add(badge);
            }
            var tag = Text((entry.Featured ? "★  " : "") + CategoryName(entry.Category), 11); tag.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(tag); content.Children.Add(top);
            var text = new StackPanel { Margin = new Thickness(0, 6, 0, 5) }; Grid.SetRow(text, 1);
            var name = Text(entry.DisplayName, 15, true, literal: true); name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxHeight = 40; text.Children.Add(name);
            text.Children.Add(Text(entry.Publisher, 11, literal: true));
            if (RepositoryLine(entry) is { } repositoryLine) text.Children.Add(repositoryLine);
            var description = Text(entry.Description, 12, literal: true); description.Margin = new Thickness(0, 4, 0, 0); description.MaxHeight = 33; description.TextTrimming = TextTrimming.CharacterEllipsis; description.ToolTip = entry.Description; text.Children.Add(description); content.Children.Add(text);
            var bottom = new DockPanel(); Grid.SetRow(bottom, 2);
            var details = Action("Details", () => OpenDetailAsync(entry)); DockPanel.SetDock(details, Dock.Right); bottom.Children.Add(details);
            var installed = controller.AllInstalledFor(entry).Length > 0;
            var state = installed ? "Uninstall" : entry.Status == "active" ? "Install" : entry.Status;
            if (installed)
            {
                var check = Text("✓", 16, true); check.SetResourceReference(TextBlock.ForegroundProperty, "AiInstalledBadgeForegroundBrush"); DockPanel.SetDock(check, Dock.Right); bottom.Children.Add(check);
            }
            var install = Action(state, () => installed ? OpenUninstallDialogAsync(entry) : OpenInstallDialogAsync(entry));
            if (installed) install.SetResourceReference(ForegroundProperty, "AiFailedBadgeForegroundBrush");
            install.ToolTip = UiText.Get(installed ? "Uninstall" : SkillInstallService.BlockReason(entry) ?? "Choose project or global installation");
            if (SkillInstallService.BlockReason(entry) is not null && state == "Install") { install.IsEnabled = false; ToolTipService.SetShowOnDisabled(install, true); }
            bottom.Children.Add(install); content.Children.Add(bottom); grid.Children.Add(Card(content));
        }
        return grid;
    }
    private string CategoryName(string id) => controller.Catalog?.Categories.FirstOrDefault(c => c.Text("id") == id).Text("name") ?? id;
    private FrameworkElement PackTitle(JsonElement item, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(SkillPackIcons.Create(item.Text("icon")));
        row.Children.Add(Text(item.Text("name"), size, true, literal: true));
        var badge = Text("✓ " + UiText.Get("Installed"), 12, true, literal: true);
        badge.Margin = new Thickness(10, 0, 0, 0);
        badge.VerticalAlignment = VerticalAlignment.Center;
        var badgeKey = PackBadgeKey(item, projectDirectory);
        badge.Visibility = controller.CachedPackInstalled(item, projectDirectory) ? Visibility.Visible : Visibility.Collapsed;
        badge.SetResourceReference(TextBlock.ForegroundProperty, "AiInstalledBadgeForegroundBrush");
        row.Children.Add(badge);
        _ = CheckPackBadgeAsync(item, badge, projectDirectory);
        return row;
    }

    private void RenderPacks()
    {
        if (pack is { } selected)
        {
            Body.Children.Add(Action("Back to packs", () => { pack = null; Render(); return Task.CompletedTask; }));
            Body.Children.Add(PackTitle(selected, 19)); Body.Children.Add(Text(selected.Text("description"), 14, literal: true));
            PackRepositoryLines(Body, selected, details: true);
            Body.Children.Add(InstallPackAction(selected));
            Body.Children.Add(Text(selected.Text("audience") + "\n" + selected.Text("notes"), 12, literal: true));
            Body.Children.Add(SkillGrid(selected.Array("skills").Select(id => controller.Catalog!.Skills.Single(s => s.Id == id.GetString())))); return;
        }
        Body.Children.Add(Heading("Skill Packs"));
        var sortHost = new WrapPanel(); SortControl(sortHost, packs: true); Body.Children.Add(sortHost);
        var grid = new AdaptiveSkillPanel();
        foreach (var item in OrderedPacks())
        {
            grid.Children.Add(PackCard(item));
        }
        Body.Children.Add(grid);
    }

    private Border PackCard(JsonElement item)
    {
        var panel = new StackPanel { MinHeight = 140 };
        panel.Children.Add(PackTitle(item, 16));
        var description = Text(item.Text("description"), 12, literal: true);
        description.MaxHeight = 34; description.TextTrimming = TextTrimming.CharacterEllipsis;
        description.ToolTip = item.Text("description"); panel.Children.Add(description);
        panel.Children.Add(Text(UiText.Format("{0} skills", item.Array("skills").Length), 11, literal: true));
        PackRepositoryLines(panel, item);
        var actions = new WrapPanel(); actions.Children.Add(InstallPackAction(item));
        actions.Children.Add(Action("View pack", () => { section = "Packs"; pack = item; Render(); Scroll.ScrollToTop(); return Task.CompletedTask; }));
        panel.Children.Add(actions); return Card(panel);
    }

    private async Task CheckPackBadgeAsync(JsonElement item, TextBlock badge, string? project)
    {
        var key = PackBadgeKey(item, project);
        var inventory = string.Join("|", controller.Installed.Select(r => r.InstallationId + r.State + r.ContentId + r.Destination));
        var requestKey = key + inventory;
        Task<bool>? check = null;
        try
        {
            if (!packBadgeChecks.TryGetValue(requestKey, out check))
                packBadgeChecks[requestKey] = check = controller.IsPackInstalledAsync(item, project);
            var installed = await check;
            if (disposed || key != PackBadgeKey(item, projectDirectory) || inventory !=
                string.Join("|", controller.Installed.Select(r => r.InstallationId + r.State + r.ContentId + r.Destination))) return;
            if (packBadgeStates.Count > 128) packBadgeStates.Clear();
            packBadgeStates[key] = installed;
            badge.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Trace.TraceWarning("Pack badge: {0}", ex.GetType().Name); }
        finally { if (check?.IsCompleted == true && packBadgeChecks.GetValueOrDefault(requestKey) == check) packBadgeChecks.Remove(requestKey); }
    }
    private string PackBadgeKey(JsonElement item, string? project) => controller.PackStatusKey(item, project);
    private void RenderSources()
    {
        Body.Children.Add(Heading("Catalog Sources", UiText.Format("{0} active", controller.Catalog!.Sources.Count(s => s.Text("id") == "rtl-terminal-skills" && s.GetProperty("defaultEnabled").GetBoolean()))));
        Body.Children.Add(Text("Local-first catalog — enabling a source does not establish trust", 13));
        foreach (var source in controller.Catalog!.Sources.OrderBy(s => s.GetProperty("priority").GetInt32()))
        {
            var native = source.Text("id") == "rtl-terminal-skills";
            var panel = new StackPanel(); var row = new DockPanel();
            var badge = Text(native ? "Enabled · Native" : source.Text("catalogUrl") == "" ? "Unavailable" : "Adapter not available", 12, true);
            badge.SetResourceReference(TextBlock.ForegroundProperty, native ? "AccentBrush" : "MutedForegroundBrush"); DockPanel.SetDock(badge, Dock.Right); row.Children.Add(badge);
            row.Children.Add(Text(source.Text("name"), 17, true, literal: true)); panel.Children.Add(row);
            panel.Children.Add(Text(source.Text("description"), 13, literal: true));
            panel.Children.Add(Text(source.Text("catalogFormat") + "  ·  " + source.Text("usableAs"), 11, literal: true));
            panel.Children.Add(Text(native ? "Verified snapshot cached locally" : "Reference only — no content is downloaded from this source", 12));
            if (native) panel.Children.Add(Text(UiText.Get("Last checked") + " " + controller.Catalog.Bundle.LastChecked.ToLocalTime().ToString("g"), 11, literal: true));
            panel.Children.Add(Action("View source", () => OpenUrl(source.Text("repository")))); Body.Children.Add(Card(panel));
        }
        var add = Action("Add Custom Source", () => Task.CompletedTask); add.IsEnabled = false; add.ToolTip = UiText.Get("External source adapters are not available in Phase 1"); ToolTipService.SetShowOnDisabled(add, true); Body.Children.Add(add);
    }
    private void RenderInstalled()
    {
        Body.Children.Add(Heading(section == "Updates" ? "Revision changes" : "Managed Skills"));
        Body.Children.Add(Text("Windows user installations managed by RTL Terminal · WSL installation is not supported", 12));
        var records = controller.Installed.AsEnumerable();
        var filters = new WrapPanel();
        Filter(filters, agent ?? "All agents", AgentCatalog.All.Select(a => (a.Id, a.Name)), agent, value => agent = value);
        SortControl(filters);
        filters.Children.Add(Action("Refresh", controller.ReadInstalledAsync)); Body.Children.Add(filters);
        if (agent is not null) records = records.Where(r => r.AgentId == agent);
        if (section == "Updates") records = records.Where(r => controller.Catalog is { } c && SkillInstallService.RevisionState(r, c) != "Current catalog revision");
        var items = records.ToArray();
        if (items.Length == 0)
        { Body.Children.Add(Text(section == "Updates" ? "No catalog revision changes" : "No managed skills yet", 19, true)); Body.Children.Add(Action("Browse Skills", () => SelectAsync("Discover"))); }
        var ranks = controller.Catalog is { } rankCatalog ? SkillOrdering.Apply(rankCatalog.Search("", deprecated: true), sorting, controller.RepositoryStats)
            .Select((s, index) => (s.Id, index)).ToDictionary(x => x.Id, x => x.index) : [];
        var groups = items.GroupBy(r => (r.SkillId, r.SourceIdentity)).AsEnumerable();
        if (sorting != SkillSort.Relevance) groups = groups.OrderBy(g => ranks.GetValueOrDefault(g.Key.SkillId, int.MaxValue)).ThenBy(g => g.Key.SkillId, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var record = group.First(); var panel = new StackPanel();
            panel.Children.Add(Text(record.Name, 18, true, literal: true)); panel.Children.Add(Text(record.Publisher, 12, literal: true));
            if (controller.Catalog?.Skills.FirstOrDefault(e => e.Id == record.SkillId && e.SourceIdentity == record.SourceIdentity) is { } statsEntry && RepositoryLine(statsEntry) is { } statsLine)
                panel.Children.Add(statsLine);
            if (controller.Catalog?.Skills.FirstOrDefault(e => e.Id == record.SkillId && e.SourceIdentity == record.SourceIdentity) is { } catalogEntry)
                foreach (var scope in group.GroupBy(r => (r.Scope, r.ProjectDirectory)))
                {
                    var missing = controller.UniversalTargets(catalogEntry, scope.Key.ProjectDirectory).Where(t => !group.Any(r => r.AgentId == t.AgentId && string.Equals(r.Destination, Path.Combine(t.Root, catalogEntry.Name), StringComparison.OrdinalIgnoreCase))).ToArray();
                    if (missing.Length > 0) panel.Children.Add(Text(UiText.Get("Partial installation") + ": " + string.Join(", ", missing.Select(t => t.AgentName).Distinct()), 11, literal: true));
                }
            var installationDetails = new StackPanel();
            foreach (var installation in controller.Installed.Where(r => r.SkillId == group.Key.SkillId && r.SourceIdentity == group.Key.SourceIdentity))
            {
                var state = Text(UiText.Get("Checking installation...") + " / " + installation.AgentId + " / " + installation.Scope, 12, literal: true);
                installationDetails.Children.Add(state); installationDetails.Children.Add(CopyableText.Create(installation.Destination, toast, true));
                installationDetails.Children.Add(CopyableText.Create(installation.Revision, toast, true));
                if (controller.Catalog is { } currentCatalog) installationDetails.Children.Add(Text(SkillInstallService.RevisionState(installation, currentCatalog), 11));
                VerifyDestination(state, installation);
            }
            panel.Children.Add(Section("More information", installationDetails, false));
            if (controller.Catalog?.Skills.FirstOrDefault(s => s.Id == record.SkillId && s.SourceIdentity == record.SourceIdentity) is { } entry)
            {
                if (section == "Updates") { panel.Children.Add(Text("Available catalog revision", 12)); panel.Children.Add(CopyableText.Create(entry.Revision, toast, true)); }
                panel.Children.Add(Action("Details", () => OpenDetailAsync(entry)));
            }
            var remove = Action("Uninstall", () => { ConfirmRemoval(record); return Task.CompletedTask; }); remove.SetResourceReference(ForegroundProperty, "AiFailedBadgeForegroundBrush");
            mutationButtons.Add(remove); panel.Children.Add(remove); Body.Children.Add(Card(panel));
        }
        Body.Children.Add(Text("Automatic updates and external skill adoption are not supported", 12));
    }
    private void RenderProfile(SkillEntry entry)
    {
        var panel = new StackPanel();
        var profile = entry.LocalProfile;
        var title = Text("Free Local Mode", 16, true);
        title.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        panel.Children.Add(title);
        if (profile is not { Reviewed: true })
            panel.Children.Add(Text("No reviewed local profile"));
        else
        {
            panel.Children.Add(Text(profile.Pricing == "free" ? "Free" : "Hybrid", 13, true));
            if (!profile.CanExecuteLocally) panel.Children.Add(Text("Local execution unavailable. Agents can run upstream instructions outside RTL Terminal. Network access, credentials and charges are not controlled.", 13, true));
            Pair(panel, "Local capabilities", string.Join(" · ", profile.Capabilities));
            if (profile.Exclusions.Length != 0) Pair(panel, "Excluded cloud features", string.Join(" · ", profile.Exclusions));
            var dependencies = SkillLocalProfile.Requirements(entry).Array("required");
            if (dependencies.Length > 0) Pair(panel, "Local requirements", string.Join("  ·  ", dependencies.Select(d => d.Text("name") + d.Text("versionConstraint"))));
            var evidence = new StackPanel();
            foreach (var note in profile.Configuration) evidence.Children.Add(Text(note, 12, literal: true));
            evidence.Children.Add(Text(profile.Finding, 13, true, literal: true));
            evidence.Children.Add(CopyableText.Create(entry.Revision, toast, true));
            evidence.Children.Add(CopyableText.Create(entry.ContentId, toast, true));
            foreach (var url in profile.Sources) evidence.Children.Add(CopyableText.Create(url, toast, true));
            panel.Children.Add(Section("Restrictions and evidence", evidence, false));
        }
        Body.Children.Add(Card(panel));
    }

    private void RenderDetail(SkillEntry entry)
    {
        Body.Children.Add(Action("Back", () => { detail = null; Render(); return Task.CompletedTask; }));
        Body.Children.Add(Heading(entry.DisplayName)); Body.Children.Add(Text(entry.Publisher + "  ·  " + CategoryName(entry.Category) + "  ·  " + UiText.Get(entry.Status), 13, literal: true));
        if (RepositoryLine(entry, details: true) is { } repositoryLine) Body.Children.Add(repositoryLine);
        Body.Children.Add(Text(entry.Description, 15, literal: true));
        Body.Children.Add(Text(string.Join("   ", entry.Data.Array("tags").Select(t => t.GetString())), 12, literal: true));
        var links = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        links.Children.Add(Action("Documentation", () => OpenUrl(entry.Data.Text("documentationUrl")))); links.Children.Add(Action("Repository", () => OpenUrl(entry.Source.Text("repository")))); Body.Children.Add(links);
        RenderProfile(entry);
        var installPanel = new StackPanel(); installPanel.Children.Add(Text("Standard installation", 17, true));
        installPanel.Children.Add(Text("Verified skill files only. Tool installation requires separate approval.", 12));
        var installedHere = controller.AllInstalledFor(entry).Length > 0;
        var reason = SkillInstallService.BlockReason(entry);
        var installAction = Action(installedHere ? "Uninstall" : "Install", () => installedHere ? OpenUninstallDialogAsync(entry) : OpenInstallDialogAsync(entry));
        if (installedHere) installAction.SetResourceReference(ForegroundProperty, "AiFailedBadgeForegroundBrush");
        installAction.IsEnabled = installedHere || reason is null;
        if (installAction.IsEnabled) mutationButtons.Add(installAction);
        installPanel.Children.Add(installAction);
        if (reason is not null && !installedHere) installPanel.Children.Add(Text(reason, 12));
        Body.Children.Add(Card(installPanel));
        var compatibilityPanel = new StackPanel();
        foreach (var definition in AgentCatalog.All) compatibilityPanel.Children.Add(Text(definition.Name + "  ·  " + UiText.Get(entry.Compatibility(definition.Id)), 13, literal: true));
        foreach (var evidence in entry.Data.GetProperty("compatibility").Array("agents"))
        { if (evidence.Text("notes") != "") compatibilityPanel.Children.Add(Text(evidence.Text("notes"), 12, literal: true)); if (evidence.Text("evidenceUrl") != "") compatibilityPanel.Children.Add(CopyableText.Create(evidence.Text("evidenceUrl"), toast, true)); }
        foreach (var environment in entry.Data.GetProperty("compatibility").Array("environments")) compatibilityPanel.Children.Add(Text(environment.Text("id") + " · " + environment.Text("status"), 12, literal: true));
        compatibilityPanel.Children.Add(Text("Unknown is not incompatible · Supporting SKILL.md does not verify this skill", 12));
        Body.Children.Add(Section("Agent Compatibility", compatibilityPanel, true));
        var requirements = new StackPanel(); var deps = SkillLocalProfile.Requirements(entry);
        requirements.Children.Add(Text(UiText.Get("Assessment") + ": " + deps.Text("status"), 12, literal: true));
        foreach (var kind in new[] { "required", "optional" }) foreach (var dep in deps.Array(kind))
        {
            var result = controller.Requirements.GetValueOrDefault(entry.Id + "|" + projectDirectory)?.FirstOrDefault(r => r.Id == dep.Text("id"));
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
            var icon = Text(result is null ? "○" : result.State == SkillRequirementState.Passed ? "✓" : result.State is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "✕" : "?", 16, true);
            icon.Width = 26; icon.SetResourceReference(TextBlock.ForegroundProperty, result is null ? "MutedForegroundBrush" : result.State == SkillRequirementState.Passed ? "AiInstalledBadgeForegroundBrush" : result.State is SkillRequirementState.Missing or SkillRequirementState.Outdated ? "AiFailedBadgeForegroundBrush" : "AiAbsentBadgeForegroundBrush");
            icon.ToolTip = UiText.Get(result?.Detail ?? "Checking requirements..."); row.Children.Add(icon);
            row.Children.Add(Text(UiText.Get(kind) + " · " + dep.Text("name") + " " + dep.Text("versionConstraint") + "\n" + UiText.Get(result?.Detail ?? "Checking requirements..."), 13, literal: true));
            requirements.Children.Add(row);
        }
        if (deps.Array("required").Length == 0 && deps.Array("optional").Length == 0) requirements.Children.Add(Text(deps.Text("status") == "audited" ? "No dependencies declared in the audited metadata" : "Dependencies have not been verified", 12));
        else requirements.Children.Add(Action("Refresh", async () =>
        {
            controller.Requirements.Remove(entry.Id + "|" + projectDirectory); Render();
            await controller.CheckRequirementsAsync(entry, projectDirectory);
            if (!disposed && ReferenceEquals(detail, entry)) Render();
        }));
        if (openDoctor is not null) requirements.Children.Add(Action("Open AI Setup Doctor", openDoctor));
        Body.Children.Add(Section("Requirements", requirements, true));
        if (entry.LocalProfile is not null)
        {
            var upstream = new StackPanel();
            var all = entry.Data.GetProperty("dependencies");
            foreach (var kind in new[] { "required", "optional" })
                foreach (var dep in all.Array(kind))
                    upstream.Children.Add(Text(UiText.Get(kind) + " · " + dep.Text("name") + " " + dep.Text("versionConstraint"), 12, literal: true));
            Body.Children.Add(Section("Upstream dependencies (information only)", upstream, false));
        }
        var security = entry.Data.GetProperty("security"); var license = entry.Data.GetProperty("license"); var securityPanel = new StackPanel();
        Pair(securityPanel, "Security review", security.Text("reviewStatus")); Pair(securityPanel, "Publisher verification", security.GetProperty("publisherVerification").Text("status"));
        Pair(securityPanel, "Manual review", security.GetProperty("manualReview").Text("status")); Pair(securityPanel, "Automated scan", security.GetProperty("automatedScan").Text("status"));
        Pair(securityPanel, "Contains scripts", security.GetProperty("containsScripts").ToString()); Pair(securityPanel, "Network", security.Text("networkRequirements")); Pair(securityPanel, "Elevated privileges", security.Text("elevatedPrivileges"));
        Pair(securityPanel, "External services", string.Join(", ", security.Array("externalServices").Select(s => s.GetString())));
        foreach (var concern in security.Array("knownConcerns")) securityPanel.Children.Add(Text(concern.GetString()!, 12, literal: true));
        foreach (var finding in security.GetProperty("automatedScan").Array("findings").Take(20)) securityPanel.Children.Add(Text(finding.Text("severity") + " · " + finding.Text("message"), 12, literal: true));
        Pair(securityPanel, "License", license.Text("spdx") + " · " + license.Text("status")); securityPanel.Children.Add(Text(license.Text("notes"), 12, literal: true));
        if (license.Text("url") != "") securityPanel.Children.Add(Action("License evidence", () => OpenUrl(license.Text("url"))));
        securityPanel.Children.Add(Text("Integrity is not authenticity or a security guarantee", 12)); Body.Children.Add(Section("Security and License", securityPanel, true));
        var source = new StackPanel();
        foreach (var value in new[] { entry.Source.Text("repository"), entry.Source.Text("path"), entry.Revision, entry.ContentId, entry.Source.Text("entryPoint") }) source.Children.Add(CopyableText.Create(value, toast, true));
        Pair(source, "File count", entry.Integrity.GetProperty("fileCount").ToString()); Pair(source, "Catalog version", controller.Catalog?.Version ?? "");
        Body.Children.Add(Section("Source Information", source, false));
    }
    private async void VerifyDestination(TextBlock label, SkillInstallRecord record)
    {
        try { await controller.VerifyInstallationAsync(record); if (disposed) return; label.Text = "\u2713 " + record.AgentId + " / " + record.Scope; label.SetResourceReference(TextBlock.ForegroundProperty, "AiInstalledBadgeForegroundBrush"); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skill inventory verification: {0}", ex.GetType().Name); if (!disposed) { label.Text = UiText.Get("Missing or modified destination") + " / " + record.AgentId + " / " + record.Scope; label.SetResourceReference(TextBlock.ForegroundProperty, "AiFailedBadgeForegroundBrush"); } }
    }
    private void ConfirmRemoval(SkillInstallRecord record)
    {
        Body.Children.Clear(); Body.Children.Add(Heading("Remove managed skill?")); Body.Children.Add(Text(record.Name, 20, true, literal: true));
        var affected = controller.Installed.Where(r => r.SkillId == record.SkillId && r.SourceIdentity == record.SourceIdentity).ToArray();
        var details = new StackPanel();
        foreach (var item in affected) { details.Children.Add(Text(item.Scope + " / " + item.AgentId, 12, literal: true)); details.Children.Add(CopyableText.Create(item.Destination, toast, true)); }
        Body.Children.Add(Section("More information", details, false));
        Body.Children.Add(Text("All managed copies across all scopes will be removed. Local edits remain protected.", 14));
        var actions = new WrapPanel();
        actions.Children.Add(Action("Uninstall", async () => { await controller.RemoveManyAsync(affected); if (!disposed) Render(); }));
        actions.Children.Add(Action("Cancel", () => { Render(); return Task.CompletedTask; })); Body.Children.Add(actions);
    }
    private static void Pair(Panel parent, string title, string value) => parent.Children.Add(Text(UiText.Get(title) + ": " + UiText.Get(value == "" ? "Unknown" : value), 13, literal: true));
    private static Expander Section(string title, UIElement content, bool expanded)
    {
        var section = new Expander { Header = UiText.Get(title), Content = content, IsExpanded = expanded, Margin = new Thickness(0, 12, 0, 10), Padding = new Thickness(0, 8, 0, 0) };
        section.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); return section;
    }
    private static TextBlock Text(string text, double size = 13, bool bold = false, bool literal = false)
    {
        var block = new TextBlock { Text = literal ? text : UiText.Get(text), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) };
        block.SetResourceReference(TextBlock.ForegroundProperty, bold ? "ChromeForegroundBrush" : "MutedForegroundBrush");
        if (literal) block.FlowDirection = text.Any(c => c is >= '\u0600' and <= '\u06ff') ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        return block;
    }
    private static TextBlock Heading(string title, string? count = null) { var block = Text(UiText.Get(title) + (count is null ? "" : "  ·  " + count), 19, true, literal: true); block.Margin = new Thickness(0, 8, 0, 12); return block; }
    private static Border Card(UIElement content)
    {
        var card = new Border { Child = content, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(15), Margin = new Thickness(0, 0, 10, 10) };
        card.SetResourceReference(BackgroundProperty, "MenuBackgroundBrush"); card.SetResourceReference(BorderBrushProperty, "ToolbarBorderBrush"); return card;
    }
    private Button Action(string title, Func<Task> action)
    {
        var button = new Button { Content = UiText.Get(title), ToolTip = UiText.Get(title), HorizontalAlignment = UiText.Current == UiLanguage.English ? HorizontalAlignment.Left : HorizontalAlignment.Right };
        AutomationProperties.SetName(button, UiText.Get(title));
        button.Click += async (_, e) =>
        {
            e.Handled = true; using var busy = new ButtonBusyScope(button);
            try { await Dispatcher.Yield(DispatcherPriority.Render); if (!disposed) await action(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { controller.Fail(ex); }
        };
        return button;
    }
    private static Task OpenUrl(string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.UserInfo == "" && uri.IsDefaultPort)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await controller.RefreshAsync();
    private void CancelLoading_Click(object sender, RoutedEventArgs e) => controller.CancelRefresh();
    private void More_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu(); menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
        var information = new MenuItem { Header = UiText.Get("Cache information") }; information.Click += (_, _) =>
        {
            Body.Children.Clear(); Body.Children.Add(Heading("Cache information"));
            if (controller.Catalog is { } catalog)
            {
                foreach (var value in new[] { catalog.Version, catalog.ContentId, catalog.Bundle.Commit, catalog.Bundle.FetchedAt.ToLocalTime().ToString("g") }) Body.Children.Add(CopyableText.Create(value, toast, true));
                Body.Children.Add(Text(UiText.Get("Last successful refresh") + " " + catalog.Bundle.FetchedAt.ToLocalTime().ToString("g"), 12, literal: true));
            }
            Body.Children.Add(Action("Clear catalog cache", controller.ClearCacheAsync));
            Body.Children.Add(Text("Installed skill records and files are stored separately and will not be removed", 13)); Body.Children.Add(Action("Back", () => { Render(); return Task.CompletedTask; }));
        };
        menu.Items.Add(information); menu.PlacementTarget = (Button)sender; menu.IsOpen = true;
    }
    public void Dispose() { if (disposed) return; disposed = true; activeDialogScope?.Dispose(); Loaded -= FirstLoaded; UiText.Changed -= LanguageChanged; controller.Changed -= Changed; controller.Dispose(); Body.Children.Clear(); }
}

// Bounded visual construction: discovery paginates at 24 cards. This panel only
// measures that page and adapts without rebuilding items on every resize.
internal sealed class AdaptiveSkillPanel : Panel
{
    private int Columns(double width) => Math.Clamp((int)(double.IsFinite(width) ? width / 270 : 4), 1, 4);
    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsFinite(available.Width) ? available.Width : 1080; var columns = Columns(width); var height = 0d;
        for (var i = 0; i < Children.Count; i += columns)
        {
            var row = 0d; for (var j = i; j < Math.Min(i + columns, Children.Count); j++) { Children[j].Measure(new Size(width / columns, double.PositiveInfinity)); row = Math.Max(row, Children[j].DesiredSize.Height); }
            height += row;
        }
        return new Size(width, height);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = Columns(finalSize.Width); var top = 0d;
        for (var i = 0; i < Children.Count; i += columns)
        {
            var height = Enumerable.Range(i, Math.Min(columns, Children.Count - i)).Max(j => Children[j].DesiredSize.Height);
            for (var j = i; j < Math.Min(i + columns, Children.Count); j++) Children[j].Arrange(new Rect((j - i) * finalSize.Width / columns, top, finalSize.Width / columns, height));
            top += height;
        }
        return finalSize;
    }
}
