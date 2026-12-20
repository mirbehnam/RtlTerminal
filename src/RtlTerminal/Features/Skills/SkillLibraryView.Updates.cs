using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace RtlTerminal.Skills;

internal partial class SkillLibraryView
{
    private SkillUpdatePlan[]? updateConfirmation;
    private bool confirmRollback;
    private SkillUpdatePlan[]? renderedPlans;
    private string[]? renderedUpdateOutcomes;
    private bool renderedCheckingUpdates, renderedUpdating, renderedStaleUpdates;
    private readonly HashSet<string> selectedUpdateDestinations = new(StringComparer.OrdinalIgnoreCase);

    private bool UpdateViewChanged() => !ReferenceEquals(renderedPlans, controller.UpdatePlans) ||
        !ReferenceEquals(renderedUpdateOutcomes, controller.UpdateOutcomes) ||
        renderedCheckingUpdates != controller.CheckingUpdates || renderedUpdating != controller.CanCancelSkillUpdate ||
        renderedStaleUpdates != controller.UpdatesAreStale;

    private void RenderUpdates()
    {
        renderedPlans = controller.UpdatePlans;
        renderedUpdateOutcomes = controller.UpdateOutcomes;
        renderedCheckingUpdates = controller.CheckingUpdates;
        renderedUpdating = controller.CanCancelSkillUpdate;
        renderedStaleUpdates = controller.UpdatesAreStale;
        Body.Children.Add(Heading(updateConfirmation is null ? "Updates" : confirmRollback ? "Review skill rollback" : "Review skill updates"));
        if (controller.CanCancelSkillUpdate)
        {
            Body.Children.Add(Action("Cancel", () => { controller.CancelSkillUpdate(); return Task.CompletedTask; }));
            return;
        }
        if (updateConfirmation is { } approved)
        {
            Body.Children.Add(Text("Close affected agent sessions before continuing. Start a new session to load the changed skills.", 14, true));
            Body.Children.Add(Text("Dependencies are listed for review. Install tools separately if needed."));
            foreach (var plan in approved) Body.Children.Add(UpdateCard(plan, confirmRollback, preview: true));
            var buttons = new WrapPanel();
            var commit = Action(confirmRollback ? "Roll back skill" : "Confirm skill updates", async () =>
            {
                var rollback = confirmRollback;
                updateConfirmation = null;
                await controller.RunSkillUpdatesAsync(approved, rollback);
                if (!disposed) Render();
            });
            commit.IsEnabled = !controller.Mutating && !controller.Busy;
            buttons.Children.Add(commit);
            buttons.Children.Add(Action("Cancel", () => { updateConfirmation = null; Render(); return Task.CompletedTask; }));
            Body.Children.Add(buttons);
            return;
        }
        if (controller.UpdatesCheckedAt is { } checkedAt)
            Pair(Body, "Last checked", checkedAt.ToLocalTime().ToString("g"));
        if (controller.UpdatesAreStale && controller.UpdatesCheckedAt is not null)
            Body.Children.Add(Text("Cached update results may be stale"));
        if (controller.CheckingUpdates) Body.Children.Add(Text("Checking installation..."));
        if (controller.UpdateOutcomes.Length > 0)
        {
            var outcomes = new StackPanel();
            foreach (var result in controller.UpdateOutcomes) outcomes.Children.Add(Text(result, literal: true));
            outcomes.Children.Add(Text("Start a new agent session to reload its skills."));
            Body.Children.Add(Card(outcomes));
        }
        var actions = new WrapPanel();
        var eligible = controller.UpdatePlans.Where(p => p.CanUpdate && controller.Catalog?.Bundle.Channel == SkillCatalogChannel.Current &&
            controller.Catalog.Bundle.Commit == p.CatalogCommit).ToArray();
        var selected = Action("Update selected", () =>
        {
            ReviewUpdates(eligible.Where(p => selectedUpdateDestinations.Contains(p.Installed.Destination)).ToArray(), false);
            return Task.CompletedTask;
        });
        selected.IsEnabled = eligible.Any(p => selectedUpdateDestinations.Contains(p.Installed.Destination));
        actions.Children.Add(selected);
        var all = Action("Update all eligible", () => { ReviewUpdates(eligible, false); return Task.CompletedTask; });
        all.IsEnabled = eligible.Length > 0;
        actions.Children.Add(all);
        actions.Children.Add(Action("Check for skill updates", controller.RefreshSkillUpdatesAsync));
        Body.Children.Add(actions);
        if (controller.UpdatePlans.Length == 0 && !controller.CheckingUpdates)
            Body.Children.Add(Text("No managed skills yet"));
        var currentRevisions = new StackPanel();
        if (controller.UpdatePlans.Length > 0 && eligible.Length == 0 && !controller.CheckingUpdates)
            Body.Children.Add(Text("No skill updates available"));
        foreach (var plan in controller.UpdatePlans.OrderByDescending(p => p.CanUpdate))
        {
            var card = UpdateCard(plan, false, preview: false);
            var content = (StackPanel)card.Child;
            if (eligible.Contains(plan))
            {
                var checkbox = new CheckBox { Content = UiText.Get("Select for update"),
                    IsChecked = selectedUpdateDestinations.Contains(plan.Installed.Destination) };
                checkbox.SetResourceReference(ForegroundProperty, "ChromeForegroundBrush");
                checkbox.Checked += (_, _) =>
                {
                    selectedUpdateDestinations.Add(plan.Installed.Destination);
                    selected.IsEnabled = true;
                };
                checkbox.Unchecked += (_, _) =>
                {
                    selectedUpdateDestinations.Remove(plan.Installed.Destination);
                    selected.IsEnabled = eligible.Any(p => selectedUpdateDestinations.Contains(p.Installed.Destination));
                };
                content.Children.Add(checkbox);
                content.Children.Add(Action("Update available", () => { ReviewUpdates([plan], false); return Task.CompletedTask; }));
            }
            if (plan.Previous is not null)
                content.Children.Add(Action("Roll back skill", () => { ReviewUpdates([plan], true); return Task.CompletedTask; }));
            if (plan.State == SkillUpdateState.Current) currentRevisions.Children.Add(card);
            else Body.Children.Add(card);
        }
        if (currentRevisions.Children.Count > 0)
            Body.Children.Add(Section(UiText.Get("Up-to-date installations") + " · " + currentRevisions.Children.Count, currentRevisions, false));
    }

    private void ReviewUpdates(SkillUpdatePlan[] plans, bool rollback)
    {
        if (plans.Length == 0 || controller.Mutating || controller.Busy) return;
        updateConfirmation = plans;
        confirmRollback = rollback;
        Render();
        Scroll.ScrollToTop();
    }

    private Border UpdateCard(SkillUpdatePlan plan, bool rollback, bool preview)
    {
        var panel = new StackPanel();
        var current = plan.Installed;
        panel.Children.Add(Text(current.Name, 17, true, literal: true));
        if (!rollback) panel.Children.Add(Text(plan.Label, 13, true));
        var owners = plan.Owners.Select(o => o.AgentId + " / " + UiText.Get(o.Scope)).Distinct();
        panel.Children.Add(Text(string.Join(" · ", owners), 12, literal: true));
        panel.Children.Add(CopyableText.Create(current.Destination, toast, true));
        Pair(panel, "Installed revision", current.Revision);
        if (plan.Entry is { } dated) Pair(panel, "Catalog updated", dated.Data.Text("updatedAt"));
        var target = rollback ? plan.Previous?.Revision : plan.Entry?.Revision;
        if (target is not null) Pair(panel, "Target skill revision", target);
        if (!preview) return Card(panel);
        var review = rollback ? plan.Previous?.Review : SkillReview.From(plan.Entry!);
        var before = SkillUpdatePlan.Files(current.Manifest, null);
        var after = rollback ? SkillUpdatePlan.Files(plan.Previous!.Manifest, null) : SkillUpdatePlan.Files(plan.Entry!.Integrity, review);
        var added = after.Keys.Except(before.Keys).Order(StringComparer.Ordinal).ToArray();
        var removed = before.Keys.Except(after.Keys).Order(StringComparer.Ordinal).ToArray();
        var changed = before.Keys.Intersect(after.Keys).Where(path => before[path] != after[path]).Order(StringComparer.Ordinal).ToArray();
        var files = new StackPanel();
        FileReview(files, "Files added", added);
        FileReview(files, "Files removed", removed);
        FileReview(files, "Files changed", changed);
        panel.Children.Add(files);
        ReviewMetadata(panel, "License", current.Review?.License, review?.License,
            m => m.Text("spdx") + " · " + m.Text("path") + " · " + m.Text("evidenceHash"));
        ReviewMetadata(panel, "Free Local Mode", current.Review?.Profile, review?.Profile, ProfileReview);
        ReviewMetadata(panel, "Dependencies", current.Review?.Dependencies, review?.Dependencies,
            m => UiText.Get("Required") + " · " + DependencyReview(m, "required") + Environment.NewLine +
                UiText.Get("Optional") + " · " + DependencyReview(m, "optional"));
        return Card(panel);
    }

    private static string ProfileReview(JsonElement profile) => string.Join(Environment.NewLine,
        new[] { profile.Text("pricing") }.Concat(new[] { "freeCapabilities", "excludedCloudCapabilities", "configuration" }
            .SelectMany(key => profile.Array(key)).Select(item => item.GetString() ?? "")));

    private static string DependencyReview(JsonElement dependencies, string key) =>
        string.Join(", ", dependencies.Array(key).Select(d => d.Text("id") + " " + d.Text("versionConstraint")));

    private static void FileReview(Panel panel, string title, string[] paths)
    {
        Pair(panel, title, paths.Length.ToString());
        if (paths.Length == 0) return;
        var list = new TextBox { Text = string.Join(Environment.NewLine, paths), IsReadOnly = true,
            FlowDirection = FlowDirection.LeftToRight, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(Section(title, list, false));
    }

    private static void ReviewMetadata(Panel panel, string title, JsonElement? old, JsonElement? next, Func<JsonElement, string> describe)
    {
        var detail = new StackPanel();
        var previousText = old is { ValueKind: JsonValueKind.Object } previous ? describe(previous) : UiText.Get("Unknown");
        var targetText = next is { ValueKind: JsonValueKind.Object } target ? describe(target) : UiText.Get("Unknown");
        Pair(detail, "Installed", previousText);
        Pair(detail, "Target metadata", targetText);
        panel.Children.Add(Section(title, detail, previousText != targetText));
    }
}
