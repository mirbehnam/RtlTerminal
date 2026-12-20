using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace RtlTerminal.Skills;

internal partial class SkillLibraryView
{
    private SkillSort sorting = SkillSort.MostForked;
    private bool sortingSelected;
    private SkillRepositoryStats? renderedStats;
    private static readonly (SkillSort Sort, string Label)[] sortChoices = [
        (SkillSort.Relevance, "Recommended order"), (SkillSort.MostStars, "Most stars"), (SkillSort.MostForked, "Most forks"),
        (SkillSort.NameAscending, "Name A–Z"), (SkillSort.NameDescending, "Name Z–A"),
        (SkillSort.RecentlyAdded, "Recently added"), (SkillSort.CatalogUpdated, "Catalog updated"), (SkillSort.Publisher, "Publisher")];
    private void SortControl(Panel parent, bool packs = false)
    {
        var activeSort = packs && (!sortingSelected || sorting is SkillSort.RecentlyAdded or SkillSort.CatalogUpdated or SkillSort.Publisher) ? SkillSort.Relevance : sorting;
        Button? button = null;
        button = Action(UiText.Get("Sort by") + ": " + UiText.Get(sortChoices.First(x => x.Sort == activeSort).Label), () =>
        {
            var menu = new ContextMenu(); menu.SetResourceReference(StyleProperty, "DarkContextMenuStyle");
            foreach (var (value, label) in sortChoices.Where(x => !packs || x.Sort is SkillSort.Relevance or SkillSort.MostStars or SkillSort.MostForked or SkillSort.NameAscending or SkillSort.NameDescending))
            {
                var item = new MenuItem { Header = UiText.Get(label), IsCheckable = true, IsChecked = activeSort == value };
                item.Click += (_, _) => { sorting = value; sortingSelected = true; page = 0; Render(); };
                menu.Items.Add(item);
            }
            button!.ContextMenu = menu; menu.PlacementTarget = button; menu.IsOpen = true; return Task.CompletedTask;
        });
        button.Margin = new Thickness(0, 0, 6, 6);
        button.ToolTip = UiText.Get("Repository counts are not ratings of individual skills. Unknown values sort last.");
        AutomationProperties.SetAutomationId(button, "SkillSort");
        AutomationProperties.SetName(button, UiText.Get("Sort by")); parent.Children.Add(button);
    }
    private IEnumerable<JsonElement> OrderedPacks()
    {
        var packs = controller.Catalog!.Packs.AsEnumerable();
        var sorting = sortingSelected ? this.sorting : SkillSort.Relevance;
        var names = StringComparer.OrdinalIgnoreCase;
        if (sorting is SkillSort.MostStars or SkillSort.MostForked)
        {
            long? Count(JsonElement pack)
            {
                var rows = controller.RepositoryStats?.ForPack(pack, controller.Catalog);
                return rows is { Length: 1 } ? sorting == SkillSort.MostStars ? rows[0].Stars : rows[0].Forks : null;
            }
            return packs.OrderBy(p => Count(p) is null).ThenByDescending(Count).ThenBy(p => p.Text("name"), names).ThenBy(p => p.Text("id"), StringComparer.Ordinal);
        }
        if (sorting == SkillSort.NameAscending) return packs.OrderBy(p => p.Text("name"), names).ThenBy(p => p.Text("id"), StringComparer.Ordinal);
        if (sorting == SkillSort.NameDescending) return packs.OrderByDescending(p => p.Text("name"), names).ThenBy(p => p.Text("id"), StringComparer.Ordinal);
        return packs.OrderBy(p => p.TryGetProperty("order", out var order) && order.TryGetInt32(out var value) ? value : int.MaxValue);
    }
    private TextBlock? RepositoryLine(SkillEntry entry, bool details = false)
    {
        var stats = controller.RepositoryStats?.Find(entry);
        if (stats is null && !details) return null;
        var text = Text(stats is null ? "Repository statistics unavailable" : SkillStatisticsText.Counts(stats), 11, literal: stats is not null);
        text.FlowDirection = FlowDirection.LeftToRight;
        text.ToolTip = stats is null ? UiText.Get("Repository statistics unavailable") : SkillStatisticsText.Details(stats, controller.RepositoryStats!.Bundle.Seed, controller.StatisticsError is not null);
        AutomationProperties.SetName(text, text.ToolTip?.ToString() ?? text.Text);
        return text;
    }
    private void PackRepositoryLines(Panel panel, JsonElement pack, bool details = false)
    {
        var rows = controller.RepositoryStats?.ForPack(pack, controller.Catalog!);
        if (rows is null) return;
        if (rows.Length == 1)
        {
            var label = Text(rows[0].FullName + "  ·  " + SkillStatisticsText.Counts(rows[0]), 11, literal: true);
            label.ToolTip = SkillStatisticsText.Details(rows[0], controller.RepositoryStats!.Bundle.Seed, controller.StatisticsError is not null);
            label.FlowDirection = FlowDirection.LeftToRight; panel.Children.Add(label);
        }
        else if (rows.Length > 1)
        {
            var label = Text(UiText.Format("{0} distinct repositories", rows.Length), 11, literal: true);
            label.ToolTip = string.Join("\n", rows.Select(r => r.FullName + "  ·  " + SkillStatisticsText.Counts(r)));
            panel.Children.Add(label);
            if (details) foreach (var row in rows)
            {
                var source = Text(row.FullName + "  ·  " + SkillStatisticsText.Counts(row), 12, literal: true);
                source.ToolTip = SkillStatisticsText.Details(row, controller.RepositoryStats!.Bundle.Seed, controller.StatisticsError is not null);
                source.FlowDirection = FlowDirection.LeftToRight; panel.Children.Add(source);
            }
        }
    }
}

internal static class SkillStatisticsText
{
    internal static string Counts(SkillRepositoryStat row)
    {
        string Count(long? n) => n?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";
        return "★ " + Count(row.Stars) + "  ·  " + UiText.Get("Forks") + " " + Count(row.Forks) +
            (row.IsStale(DateTimeOffset.UtcNow) ? "  ·  " + UiText.Get("Stale") : "");
    }
    internal static string Details(SkillRepositoryStat row, bool seed, bool offline) => row.FullName + "\n" +
        UiText.Get("GitHub repository statistics, not individual skill ratings") + "\n" +
        UiText.Get(row.FetchedAt is null ? "Repository statistics unavailable" : "Last checked") + " " + row.FetchedAt?.ToLocalTime().ToString("g") +
        (seed || row.FromSeed ? "\n" + UiText.Get("Catalog statistics seed") : "") +
        (offline ? "\n" + UiText.Get("Showing cached repository statistics") : "");
}
