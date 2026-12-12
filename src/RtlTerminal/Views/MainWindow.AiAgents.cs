using System.IO;
using System.Windows;
using System.Windows.Controls;
using RtlTerminal.AI;

namespace RtlTerminal;

public partial class MainWindow
{
    private bool doctorOpening;
    private async void AiDoctor_Click(object sender, RoutedEventArgs e) => await OpenDoctorAsync();

    private async Task OpenDoctorAsync()
    {
        if (doctorOpening || _windowClosed) return;
        doctorOpening = true;
        try
        {
            var access = await Task.Run(() => DoctorAccess.Request(DoctorRepairCommands.IsAdministrator()));
            if (_windowClosed) return;
            if (access == DoctorAccessResult.Allowed) OpenDoctorCore();
            else if (access == DoctorAccessResult.Failed)
                UiText.Show(this, "Administrator permission is required to open AI Setup Doctor.", "AI Setup Doctor");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Doctor access: {0}", ex.GetType().Name);
            if (!_windowClosed) UiText.Show(this, "Administrator permission is required to open AI Setup Doctor.", "AI Setup Doctor");
        }
        finally { doctorOpening = false; }
    }

    private void OpenDoctorCore()
    {
        try
        {
            var existing = _tabs.FirstOrDefault(t => t.InternalContent is DoctorView);
            if (existing is not null) { ShowTab(existing); return; }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var manager = EnsureAiManager();
            var diagnosticService = new DiagnosticService(
                manager,
                activePanesProvider: () => _tabs
                    .Where(t => t.InternalContent is null)
                    .SelectMany(t => t.Panes)
                    .Select(p => (p.Title, p.EnvironmentPathAtStart))
                    .ToArray());
            var view = new DoctorView(RunTerminalCommandAsync, ActivePane?.CurrentDirectory ?? home, manager, diagnosticService);
            var pane = CreatePane(TerminalProfile.PowerShell); // Visual template only; no shell is started.
            var tab = new TerminalTab(pane) { InternalContent = view, CustomTitle = UiText.Get("AI Setup Doctor"), BackgroundColor = System.Windows.Media.Color.FromRgb(220, 15, 62) };
            _tabs.Add(tab); ShowTab(tab);
            view.Focus();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("AI doctor open: {0}", ex.GetType().Name);
            UiText.Show(this, "AI Setup Doctor could not be opened. Other terminals are unaffected.", "AI Setup Doctor");
        }
    }

    private void AiAgents_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var existing = _tabs.FirstOrDefault(t => t.InternalContent is AgentsView);
            if (existing is not null) { ShowTab(existing); return; }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            // Everything AI-specific, including the view and services, starts here.
            var view = new AgentsView(RunTerminalCommandAsync, ActivePane?.CurrentDirectory ?? home, EnsureAiManager(), OpenDoctorAsync);
            var pane = CreatePane(TerminalProfile.PowerShell); // Visual template only; no shell is started.
            var tab = new TerminalTab(pane) { InternalContent = view, CustomTitle = UiText.Get("AI Agents"), BackgroundColor = System.Windows.Media.Color.FromRgb(220, 15, 62) };
            _tabs.Add(tab); ShowTab(tab);
            view.Focus();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("AI open: {0}", ex.GetType().Name);
            UiText.Show(this, "AI Agents could not be opened. Other terminals are unaffected.", "AI Agents");
        }
    }

    private async Task<CommandResult> RunTerminalCommandAsync(CommandPlan plan, CancellationToken cancellation)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        TerminalCommandScript script;
        try { script = await Task.Run(() => new TerminalCommandScript(plan), stop.Token); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return new(null, true); }
        using var scriptLifetime = script;
        if (_windowClosed || stop.IsCancellationRequested) return new(null, true);
        var pane = CreatePane(TerminalProfile.PowerShell);
        var tab = new TerminalTab(pane) { CustomTitle = plan.Title, CommandCancellation = stop };
        _tabs.Add(tab);
        if (plan.StartInBackground && _activeTab is not null) RebuildTabStrip(); else ShowTab(tab);
        var ready = new TaskCompletionSource<ConPtySession?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pane.CommandEnded = () => ended.TrySetResult(true);
        StartPaneCore(pane, plan.WorkingDirectory, false, true, script.CommandLine, session =>
        {
            if (session is not null && stop.IsCancellationRequested) _ = Task.Run(session.Dispose);
            ready.TrySetResult(session);
        });
        try
        {
            var session = await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), stop.Token);
            if (session is null) throw new IOException("The command terminal could not be started.");
            // Cancellation terminates this tab's existing session, never another terminal.
            using var registration = stop.Token.Register(() => { _ = Task.Run(session.Dispose); });
            await Task.WhenAny(script.Completion, ended.Task).WaitAsync(stop.Token);
            if (!script.Completion.IsCompleted) throw new IOException("The terminal exited before reporting the command result.");
            var exit = await script.Completion;
            var verified = exit == 0;
            if (verified && plan.Verify is not null)
            {
                tab.CustomTitle = "Verifying: " + plan.Title; RebuildTabStrip();
                try { verified = await plan.Verify(stop.Token); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.TraceWarning("Operation verification: {0}", ex.GetType().Name);
                    tab.CustomTitle = "Verification pending: " + plan.Title; tab.CommandVerified = null;
                    if (!_windowClosed) RebuildTabStrip();
                    return new(exit, false, "Command completed successfully, but installation verification could not finish. Refresh the installation to verify it.", Verified: null);
                }
            }
            tab.CustomTitle = plan.ExitTitle?.Invoke(exit) ?? (verified ? plan.VerifiedTitle ?? "Completed: " + plan.Title : exit == 0 ? "Verification pending: " + plan.Title : "Failed: " + plan.Title);
            tab.CommandVerified = plan.ShowVerifiedIndicator && (exit != 0 || verified) ? verified : null;
            if (!_windowClosed) RebuildTabStrip();
            return new(exit, false, Verified: verified);
        }
        catch (OperationCanceledException)
        {
            stop.Cancel();
            tab.CustomTitle = "Cancelled: " + plan.Title; pane.SessionEnded = true;
            tab.CommandVerified = false;
            return new(null, true);
        }
        catch (Exception ex)
        {
            if (!script.Completion.IsCompleted) stop.Cancel();
            System.Diagnostics.Trace.TraceWarning("Terminal operation {0}: {1}", plan.OperationId, ex.GetType().Name);
            tab.CustomTitle = "Failed: " + plan.Title;
            tab.CommandVerified = false;
            return new(null, false, "Command completion could not be verified.");
        }
        finally
        {
            tab.CommandCancellation = null;
            pane.CommandEnded = null;
            if (!_windowClosed && _tabs.Contains(tab))
            {
                if (plan.CloseOnVerifiedSuccess && tab.CommandVerified == true)
                    CloseTabCore(tab, focusActiveView: false);
                else if (plan.ActivateOnFailure && tab.CommandVerified != true && !cancellation.IsCancellationRequested)
                    ShowTab(tab);
                else RebuildTabStrip();
            }
        }
    }
}
