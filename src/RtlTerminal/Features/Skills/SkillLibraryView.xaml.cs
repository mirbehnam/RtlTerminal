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
    private readonly Dictionary<string, double> scrollPositions = [];
    private string section = "Discover", query = "";
    private string? category, publisher, agent, compatibility;
    private bool featuredOnly, deprecated, disposed, rebuilding;
    private int page;
    private SkillEntry? detail;
    private JsonElement? pack;
    private SkillTarget? target;
    private SkillCatalog? renderedCatalog;
    private SkillTarget[]? renderedTargets;
    private SkillInstallRecord[]? renderedInstalled;
    private readonly List<Button> mutationButtons = [];
    private readonly Dictionary<string, Button> navigation = [];
    internal SkillLibraryView(SkillLibraryController? controller = null, Func<Task>? openDoctor = null)
    {
        Interlocked.Increment(ref SkillActivity.Views);
        this.controller = controller ?? new(); this.openDoctor = openDoctor;
        InitializeComponent(); Grid.SetRowSpan(toast, 4); Root.Children.Add(toast);
        AutomationProperties.SetLiveSetting(StatusText, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(ErrorText, AutomationLiveSetting.Polite);
        this.controller.Changed += Changed; UiText.Changed += LanguageChanged;
        LanguageChanged(); Loaded += FirstLoaded;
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
        foreach (var button in mutationButtons) button.IsEnabled = !controller.Mutating && !controller.Busy;
        if (catalog is null || !ReferenceEquals(renderedCatalog, catalog) || !ReferenceEquals(renderedInstalled, controller.Installed) || !ReferenceEquals(renderedTargets, controller.Targets)) Render();
    }
    private void Render()
    {
        if (disposed || rebuilding) return; rebuilding = true;
        try
        {
            renderedCatalog = controller.Catalog; renderedInstalled = controller.Installed; renderedTargets = controller.Targets;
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
        filters.Children.Add(Action("Reset filters", () => { category = publisher = agent = compatibility = null; featuredOnly = deprecated = false; query = ""; page = 0; Render(); return Task.CompletedTask; }));
        var results = new StackPanel(); Body.Children.Add(results);
        void Results()
        {
            results.Children.Clear();
            using var span = StartupPerformance.Measure("Skills.LocalSearch");
            var all = controller.Catalog.Search(query, category, publisher, agent, compatibility, featuredOnly, deprecated).ToArray();
            if (query == "" && category is null && publisher is null && agent is null && compatibility is null && !featuredOnly && !deprecated)
            { results.Children.Add(Heading("Featured Skills")); results.Children.Add(SkillGrid(all.Where(s => s.Featured).Take(8))); }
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
    private AdaptiveSkillPanel SkillGrid(IEnumerable<SkillEntry> entries)
    {
        var grid = new AdaptiveSkillPanel();
        foreach (var entry in entries)
        {
            var content = new Grid { Height = 182 };
            content.RowDefinitions.Add(new() { Height = GridLength.Auto }); content.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); content.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var top = new DockPanel(); var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2,2 L14,2 14,17 2,17 Z M5,6 L11,6 M5,10 L11,10"), StrokeThickness = 1.4, Width = 16, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 7, 0) };
            icon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "AccentBrush"); top.Children.Add(icon);
            var tag = Text((entry.Featured ? "★  " : "") + CategoryName(entry.Category), 11); tag.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(tag); content.Children.Add(top);
            var text = new StackPanel { Margin = new Thickness(0, 10, 0, 8) }; Grid.SetRow(text, 1);
            var name = Text(entry.DisplayName, 16, true, literal: true); name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxHeight = 42; text.Children.Add(name);
            text.Children.Add(Text(entry.Publisher, 11, literal: true));
            var description = Text(entry.Description, 12, literal: true); description.Margin = new Thickness(0, 7, 0, 0); description.MaxHeight = 48; description.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(description); content.Children.Add(text);
            var bottom = new DockPanel(); Grid.SetRow(bottom, 2);
            var details = Action("Details", () => { detail = entry; Render(); Scroll.ScrollToTop(); return Task.CompletedTask; }); DockPanel.SetDock(details, Dock.Right); bottom.Children.Add(details);
            var state = controller.Installed.Any(i => i.SkillId == entry.Id) ? "Installed" : entry.Status == "active" ? "Install" : entry.Status;
            var install = Action(state, () => { detail = entry; Render(); Scroll.ScrollToTop(); return Task.CompletedTask; }); install.ToolTip = UiText.Get(SkillInstallService.BlockReason(entry) ?? "Review the skill and choose an agent before installing");
            if (SkillInstallService.BlockReason(entry) is not null && state == "Install") { install.IsEnabled = false; ToolTipService.SetShowOnDisabled(install, true); }
            bottom.Children.Add(install); content.Children.Add(bottom); grid.Children.Add(Card(content));
        }
        return grid;
    }
    private string CategoryName(string id) => controller.Catalog?.Categories.FirstOrDefault(c => c.Text("id") == id).Text("name") ?? id;
    private void RenderPacks()
    {
        if (pack is { } selected)
        {
            Body.Children.Add(Action("Back to packs", () => { pack = null; Render(); return Task.CompletedTask; }));
            Body.Children.Add(Heading(selected.Text("name"))); Body.Children.Add(Text(selected.Text("description"), 14, literal: true));
            Body.Children.Add(Text(selected.Text("audience") + "\n" + selected.Text("notes"), 12, literal: true));
            Body.Children.Add(SkillGrid(selected.Array("skills").Select(id => controller.Catalog!.Skills.Single(s => s.Id == id.GetString())))); return;
        }
        Body.Children.Add(Heading("Skill Packs")); var grid = new AdaptiveSkillPanel();
        foreach (var item in controller.Catalog!.Packs)
        {
            var panel = new StackPanel { MinHeight = 150 }; panel.Children.Add(Text(item.Text("name"), 18, true, literal: true));
            panel.Children.Add(Text(item.Text("description"), 13, literal: true)); panel.Children.Add(Text(UiText.Format("{0} skills", item.Array("skills").Length), 12, literal: true));
            panel.Children.Add(Action("View pack", () => { pack = item; Render(); Scroll.ScrollToTop(); return Task.CompletedTask; })); grid.Children.Add(Card(panel));
        }
        Body.Children.Add(grid);
    }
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
        filters.Children.Add(Action("Refresh", controller.ReadInstalledAsync)); Body.Children.Add(filters);
        if (agent is not null) records = records.Where(r => r.AgentId == agent);
        if (section == "Updates") records = records.Where(r => controller.Catalog is { } c && SkillInstallService.RevisionState(r, c) != "Current catalog revision");
        var items = records.ToArray();
        if (items.Length == 0)
        { Body.Children.Add(Text(section == "Updates" ? "No catalog revision changes" : "No managed skills yet", 19, true)); Body.Children.Add(Action("Browse Skills", () => SelectAsync("Discover"))); }
        foreach (var record in items)
        {
            var panel = new StackPanel(); panel.Children.Add(Text(record.Name, 18, true, literal: true));
            panel.Children.Add(Text($"{record.Publisher} · {record.AgentId} · {record.Environment} · {record.Scope} · {UiText.Get(record.State)}", 12, literal: true));
            panel.Children.Add(Text(record.Verification, 11));
            panel.Children.Add(CopyableText.Create(record.Destination, toast, true));
            panel.Children.Add(Text(UiText.Get("Installed at") + " " + record.InstalledAt.ToLocalTime().ToString("g"), 11, literal: true));
            panel.Children.Add(CopyableText.Create(record.Revision, toast, true));
            if (section == "Updates" && controller.Catalog?.Skills.FirstOrDefault(s => s.Id == record.SkillId && s.SourceIdentity == record.SourceIdentity) is { } available)
            {
                panel.Children.Add(Text("Available catalog revision", 12)); panel.Children.Add(CopyableText.Create(available.Revision, toast, true));
            }
            panel.Children.Add(Text(controller.Catalog is { } c ? SkillInstallService.RevisionState(record, c) : "Catalog unavailable", 12));
            if (controller.Catalog?.Skills.FirstOrDefault(s => s.Id == record.SkillId) is { } entry)
                panel.Children.Add(Action("Details", () => { detail = entry; Render(); return Task.CompletedTask; }));
            var remove = Action("Remove", () => { ConfirmRemoval(record); return Task.CompletedTask; }); mutationButtons.Add(remove); panel.Children.Add(remove);
            Body.Children.Add(Card(panel));
        }
        Body.Children.Add(Text("Automatic updates and external skill adoption are not supported", 12));
    }
    private void RenderDetail(SkillEntry entry)
    {
        Body.Children.Add(Action("Back", () => { detail = null; target = null; Render(); return Task.CompletedTask; }));
        Body.Children.Add(Heading(entry.DisplayName)); Body.Children.Add(Text(entry.Publisher + "  ·  " + CategoryName(entry.Category) + "  ·  " + UiText.Get(entry.Status), 13, literal: true));
        Body.Children.Add(Text(entry.Description, 15, literal: true));
        Body.Children.Add(Text(string.Join("   ", entry.Data.Array("tags").Select(t => t.GetString())), 12, literal: true));
        var links = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        links.Children.Add(Action("Documentation", () => OpenUrl(entry.Data.Text("documentationUrl")))); links.Children.Add(Action("Repository", () => OpenUrl(entry.Source.Text("repository")))); Body.Children.Add(links);
        var installPanel = new StackPanel(); installPanel.Children.Add(Text("Install for an agent", 17, true));
        installPanel.Children.Add(Text("Installation copies verified files only · No scripts or dependencies are executed", 12));
        var targets = new WrapPanel();
        var detect = Action("Check installed agents", controller.CheckAgentsAsync); targets.Children.Add(detect); mutationButtons.Add(detect);
        foreach (var item in controller.Targets)
        {
            var button = Action(item.AgentName, () => { target = item; Render(); return Task.CompletedTask; });
            button.SetResourceReference(ForegroundProperty, item == target ? "AccentBrush" : "ChromeForegroundBrush"); targets.Children.Add(button);
        }
        installPanel.Children.Add(targets);
        var reason = SkillInstallService.BlockReason(entry);
        if (reason is not null) installPanel.Children.Add(Text(reason, 12));
        if (target is not null)
        {
            installPanel.Children.Add(CopyableText.Create(Path.Combine(target.Root, entry.Name), toast, true));
            installPanel.Children.Add(Text("Windows · User scope · Runtime compatibility is not verified", 12));
            var install = Action("Review installation", () => { ConfirmInstall(entry, target); return Task.CompletedTask; });
            install.IsEnabled = reason is null && entry.Compatibility(target.AgentId) != "incompatible" && !controller.Mutating;
            if (install.IsEnabled) mutationButtons.Add(install); installPanel.Children.Add(install);
        }
        installPanel.Children.Add(Text("MiMo, Antigravity, custom configuration roots and WSL installation require a supported provider", 12)); Body.Children.Add(Card(installPanel));
        var compatibilityPanel = new StackPanel();
        foreach (var definition in AgentCatalog.All) compatibilityPanel.Children.Add(Text(definition.Name + "  ·  " + UiText.Get(entry.Compatibility(definition.Id)), 13, literal: true));
        foreach (var evidence in entry.Data.GetProperty("compatibility").Array("agents"))
        { if (evidence.Text("notes") != "") compatibilityPanel.Children.Add(Text(evidence.Text("notes"), 12, literal: true)); if (evidence.Text("evidenceUrl") != "") compatibilityPanel.Children.Add(CopyableText.Create(evidence.Text("evidenceUrl"), toast, true)); }
        foreach (var environment in entry.Data.GetProperty("compatibility").Array("environments")) compatibilityPanel.Children.Add(Text(environment.Text("id") + " · " + environment.Text("status"), 12, literal: true));
        compatibilityPanel.Children.Add(Text("Unknown is not incompatible · Supporting SKILL.md does not verify this skill", 12));
        Body.Children.Add(Section("Agent Compatibility", compatibilityPanel, true));
        var requirements = new StackPanel(); var deps = entry.Data.GetProperty("dependencies");
        requirements.Children.Add(Text(UiText.Get("Assessment") + ": " + deps.Text("status"), 12, literal: true));
        foreach (var kind in new[] { "required", "optional" }) foreach (var dep in deps.Array(kind))
            requirements.Children.Add(Text(UiText.Get(kind) + " · " + dep.Text("name") + " " + dep.Text("versionConstraint") + "\n" + dep.Text("notes"), 13, literal: true));
        if (deps.Array("required").Length == 0 && deps.Array("optional").Length == 0) requirements.Children.Add(Text(deps.Text("status") == "audited" ? "No dependencies declared in the audited metadata" : "Dependencies have not been verified", 12));
        if (openDoctor is not null) requirements.Children.Add(Action("Open AI Setup Doctor", openDoctor));
        Body.Children.Add(Section("Requirements", requirements, true));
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
    private void ConfirmInstall(SkillEntry entry, SkillTarget selected)
    {
        Body.Children.Clear(); Body.Children.Add(Heading("Review installation")); Body.Children.Add(Text(entry.DisplayName + " · " + selected.AgentName, 20, true, literal: true));
        Body.Children.Add(CopyableText.Create(Path.Combine(selected.Root, entry.Name), toast, true));
        Body.Children.Add(Text("This skill may instruct an agent to use tools or execute code when you invoke it later", 15));
        Body.Children.Add(Text("No skill scripts or dependencies will run during installation", 13));
        Pair(Body, "License", entry.Data.GetProperty("license").Text("spdx")); Pair(Body, "Security review", entry.Data.GetProperty("security").Text("reviewStatus"));
        Pair(Body, "Contains scripts", entry.Data.GetProperty("security").GetProperty("containsScripts").ToString());
        Pair(Body, "Network", entry.Data.GetProperty("security").Text("networkRequirements")); Pair(Body, "Elevated privileges", entry.Data.GetProperty("security").Text("elevatedPrivileges"));
        Body.Children.Add(Text("Review Requirements and license evidence in Details before continuing", 13));
        Body.Children.Add(Text("Windows verifies bytes and paths; POSIX executable modes and runtime behavior are not verified", 13));
        var consent = new CheckBox { Content = UiText.Get("I have reviewed the license, requirements and security information"), Margin = new Thickness(0, 16, 0, 16) }; consent.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush"); Body.Children.Add(consent);
        var actions = new WrapPanel(); var install = Action("Install", async () => { await controller.InstallAsync(entry, selected); if (!disposed) Render(); }); install.IsEnabled = false;
        consent.Click += (_, _) => install.IsEnabled = consent.IsChecked == true && !controller.Mutating;
        actions.Children.Add(install); actions.Children.Add(Action("Cancel", () => { Render(); return Task.CompletedTask; })); Body.Children.Add(actions); Scroll.ScrollToTop();
    }
    private void ConfirmRemoval(SkillInstallRecord record)
    {
        Body.Children.Clear(); Body.Children.Add(Heading("Remove managed skill?")); Body.Children.Add(Text(record.Name, 20, true, literal: true)); Body.Children.Add(CopyableText.Create(record.Destination, toast, true));
        Body.Children.Add(Text("Only this managed installation will be removed · Local edits block removal", 14));
        var actions = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        actions.Children.Add(Action("Remove", async () => { await controller.RemoveAsync(record); if (!disposed) Render(); }));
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
    public void Dispose() { if (disposed) return; disposed = true; Loaded -= FirstLoaded; UiText.Changed -= LanguageChanged; controller.Changed -= Changed; controller.Dispose(); Body.Children.Clear(); }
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
