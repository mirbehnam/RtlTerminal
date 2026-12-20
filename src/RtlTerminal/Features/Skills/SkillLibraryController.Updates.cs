using System.IO;

namespace RtlTerminal.Skills;

internal sealed partial class SkillLibraryController
{
    internal SkillUpdatePlan[] UpdatePlans { get; private set; } = [];
    internal DateTimeOffset? UpdatesCheckedAt { get; private set; }
    internal bool CheckingUpdates { get; private set; }
    internal bool UpdatesAreStale => Catalog is null || Catalog.NeedsAutomaticRefresh ||
        catalogOffline || UpdatesCheckedAt is null ||
        DateTimeOffset.UtcNow - UpdatesCheckedAt >= TimeSpan.FromHours(1) ||
        UpdatePlans.Any(p => p.CatalogCommit != Catalog.Bundle.Commit);
    internal string[] UpdateOutcomes { get; private set; } = [];
    private CancellationTokenSource? updateOperation;
    private bool catalogOffline;

    private bool updateCheckPending;
    internal async Task CheckSkillUpdatesAsync()
    {
        if (disposed || Mutating) return;
        if (CheckingUpdates) { updateCheckPending = true; return; }
        CheckingUpdates = true;
        Notify();
        try
        {
            do
            {
                updateCheckPending = false;
                var snapshot = Catalog;
                var records = Installed;
                var plans = await Task.Run(() => installs.PlanUpdatesAsync(records, snapshot, Token, verifyDisk: false), Token);
                if (disposed || Mutating) return;
                if (!ReferenceEquals(records, Installed) || snapshot?.Bundle.Commit != Catalog?.Bundle.Commit)
                { updateCheckPending = true; continue; }
                UpdatePlans = plans;
                UpdatesCheckedAt = DateTimeOffset.UtcNow;
            } while (updateCheckPending);
        }
        catch (OperationCanceledException) when (Token.IsCancellationRequested) { }
        catch (Exception ex) { Fail(ex); }
        finally { CheckingUpdates = false; Notify(); }
    }

    internal async Task RefreshSkillUpdatesAsync()
    {
        await RefreshAsync(false);
        await ReadInstalledAsync();
        await CheckSkillUpdatesAsync();
    }

    internal async Task RunSkillUpdatesAsync(SkillUpdatePlan[] approved, bool rollback)
    {
        if (disposed || Mutating || Busy || approved.Length == 0) return;
        var results = new List<string>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        updateOperation = stop;
        Mutating = true;
        Error = null;
        UpdateOutcomes = [];
        Notify();
        try
        {
            foreach (var plan in approved)
            {
                stop.Token.ThrowIfCancellationRequested();
                var target = plan.Installed.Destination;
                var progress = new Progress<string>(message =>
                {
                    if (disposed || !ReferenceEquals(updateOperation, stop)) return;
                    Progress = message;
                    Notify();
                });
                try
                {
                    await Task.Run(() => installs.ApplyUpdateAsync(plan, catalog, rollback, stop.Token, progress), stop.Token);
                    results.Add(target + " · " + UiText.Get(rollback ? "Previous skill revision restored" : "Skill update committed"));
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    Fail(ex);
                    results.Add(target + " · " + UiText.Get(Error ?? "Skill update failed"));
                }
            }
        }
        catch (OperationCanceledException) { Status = "Cancelled"; }
        finally
        {
            updateOperation = null;
            Mutating = false;
            Progress = null;
            UpdateOutcomes = results.ToArray();
            if (!disposed) { await ReadInstalledAsync(); await CheckSkillUpdatesAsync(); }
        }
    }

    internal bool CanCancelSkillUpdate => updateOperation is not null;
    internal void CancelSkillUpdate() => updateOperation?.Cancel();
}
