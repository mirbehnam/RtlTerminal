using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using RtlTerminal.AI;

namespace RtlTerminal;

public partial class MainWindow
{
    private AgentManager? _aiManager;
    private CancellationTokenSource? _aiLaunchLifetime;
    private int _aiPreparationQueued, _aiMenuQueued;
    private bool _agentLaunching;
    private HwndSource? _aiEnvironmentSource;
    private HwndSourceHook? _aiEnvironmentHook;
    private Task? _aiEnvironmentRefresh;

    private AgentManager EnsureAiManager()
    {
        if (_aiManager is not null) return _aiManager;
        _aiLaunchLifetime ??= new CancellationTokenSource();
        _aiManager = AgentManager.Shared;
        _aiManager.Changed += AiMenuChanged;
        UiText.Changed += AiMenuChanged;
        ObserveAiEnvironmentChanges();
        RebuildAgentLaunchMenu();
        return _aiManager;
    }
    private void ObserveAiEnvironmentChanges()
    {
        if (_aiManager is null || _aiEnvironmentHook is not null) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        _aiEnvironmentSource = HwndSource.FromHwnd(handle);
        _aiEnvironmentHook = (IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (message == 0x001A && lParam != IntPtr.Zero && string.Equals(Marshal.PtrToStringUni(lParam), "Environment", StringComparison.OrdinalIgnoreCase) && _aiEnvironmentRefresh is not { IsCompleted: false })
                _aiEnvironmentRefresh = RefreshAiEnvironmentAsync();
            return IntPtr.Zero;
        };
        _aiEnvironmentSource?.AddHook(_aiEnvironmentHook);
    }
    private async Task RefreshAiEnvironmentAsync()
    {
        try
        {
            await Task.Delay(500, _aiLaunchLifetime!.Token); // Coalesce a burst of installer broadcasts.
            if (_windowClosed || _aiManager is null) return;
            await Task.Run(() => _aiManager.RefreshLocalAsync(true, _aiLaunchLifetime.Token), _aiLaunchLifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("AI environment refresh: {0}", ex.GetType().Name); }
    }

    private void QueueAiPreparation(TerminalPane pane)
    {
        if (Interlocked.Exchange(ref _aiPreparationQueued, 1) != 0) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(async () =>
        {
            if (_windowClosed) return;
            _aiLaunchLifetime ??= new CancellationTokenSource();
            var ct = _aiLaunchLifetime.Token;
            try
            {
                var deadline = Environment.TickCount64 + 15000;
                // One bounded idle deferral, no periodic scanner or resident timer.
                while (true)
                {
                    await Task.Delay(2000, ct);
                    if (_windowClosed || Environment.TickCount64 > deadline) return;
                    if (_tabs.SelectMany(t => t.Panes).All(p => Environment.TickCount64 - Volatile.Read(ref p.LastOutputTick) >= 1800)) break;
                }
                if (!StartupPerformance.StartupReady) return;
                var manager = EnsureAiManager();
                using var timing = StartupPerformance.Measure("AI.PostReadyPreparation");
                await Task.Run(() => manager.PrepareOnceAsync(ct), ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("AI preparation: {0}", ex.GetType().Name); }
        }));
    }

    private void AiMenuChanged()
    {
        if (_windowClosed || Interlocked.Exchange(ref _aiMenuQueued, 1) != 0) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            Interlocked.Exchange(ref _aiMenuQueued, 0);
            if (!_windowClosed)
                try { RebuildAgentLaunchMenu(); }
                catch (Exception ex) { LaunchAgentMenu.IsEnabled = false; System.Diagnostics.Trace.TraceWarning("AI menu: {0}", ex.GetType().Name); }
        }));
    }

    private void RebuildAgentLaunchMenu()
    {
        // Memory only, including when the menu is opened. No PATH, process, disk or WSL work.
        LaunchAgentMenu.Items.Clear();
        var targets = AgentLaunch.Targets(_aiManager?.MemorySnapshot ?? []);
        MenuItem Item(string title, AgentLaunchTarget target)
        {
            var item = new MenuItem { Header = title, ToolTip = target.Environment + "\n" + target.Installation.Path + "\n" + UiText.Get("Last checked") + ": " + target.Checked.ToLocalTime().ToString("g") };
            item.Click += async (_, e) => { e.Handled = true; await LaunchAgentAsync(target); };
            return item;
        }
        foreach (var definition in AgentCatalog.All)
        {
            var installed = targets.Where(t => t.Definition.Id == definition.Id).ToArray();
            if (installed.Length == 0) continue;
            if (installed.Length == 1) { LaunchAgentMenu.Items.Add(Item(definition.Name, installed[0])); continue; }
            var agent = new MenuItem { Header = definition.Name };
            if (installed.Select(t => t.Environment).Distinct(StringComparer.Ordinal).Count() == 1)
            {
                foreach (var target in installed) agent.Items.Add(Item(target.Installation.Method + " · " + (target.Installation.Version ?? "?") + " · " + target.Installation.Path, target));
                LaunchAgentMenu.Items.Add(agent); continue;
            }
            foreach (var group in installed.GroupBy(t => t.Environment))
            {
                var label = group.Key == "Windows" ? "Windows" : "WSL — " + group.Key;
                if (group.Count() == 1) agent.Items.Add(Item(label, group.First()));
                else
                {
                    var environment = new MenuItem { Header = label };
                    foreach (var target in group) environment.Items.Add(Item(target.Installation.Method + " · " + (target.Installation.Version ?? "?") + " · " + target.Installation.Path, target));
                    agent.Items.Add(environment);
                }
            }
            LaunchAgentMenu.Items.Add(agent);
        }
        LaunchAgentMenu.IsEnabled = !_agentLaunching && LaunchAgentMenu.Items.Count > 0;
    }

    private static string PaneEnvironment(TerminalPane? pane) => pane?.Profile == TerminalProfile.Wsl ? pane.WslDistribution ?? "WSL (unknown)" : "Windows";

    private async Task LaunchAgentAsync(AgentLaunchTarget target)
    {
        if (_agentLaunching || _windowClosed) return;
        var manager = EnsureAiManager();
        var pane = ActivePane; var tab = _activeTab; var session = pane?.Session;
        var environment = PaneEnvironment(pane);
        if (!manager.TryBegin(target.Definition.Id, target.Environment))
        { UiText.Show(this, "An operation is already running for this agent.", "Launch Agent"); return; }
        _agentLaunching = true; LaunchAgentMenu.IsEnabled = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_aiLaunchLifetime!.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(35));
            var ct = deadline.Token;
            target = await AgentLaunch.ValidateAsync(manager, target, ct);
            bool StillValid() => !_windowClosed && pane is not null && ReferenceEquals(_activeTab, tab) && ReferenceEquals(ActivePane, pane) &&
                pane.Session == session && !pane.SessionEnded && tab?.InternalContent is null;
            var busy = pane?.Playback is not null || pane?.Recorder is not null || tab?.CommandCancellation is not null || _macroPane == pane && (_macroPreparing || _macroCancellation is not null);
            // Explicit CMD behavior: append and submit exactly as manually typed.
            // Do not clear pending input, infer shell state, or change its environment.
            if (pane?.Profile == TerminalProfile.CommandPrompt && session is not null &&
                AgentLaunch.CanReuseCommandPrompt(tab?.InternalContent is null, StillValid(), busy, target.Environment))
            {
                var input = AgentLaunch.CommandPromptInput(target) + "\r";
                pane.Buffer?.InvalidateQuickInput();
                var sent = await session.WriteInputAsync(input, false, ct);
                if (sent.Success || sent.MayHaveWritten) pane.HasUserInput = true;
                if (!sent.Success) throw new IOException("Agent launch could not be confirmed. Check the current terminal before trying again.");
                if (!_windowClosed && StillValid()) pane.View.Focus();
                return;
            }
            var launchPath = await Task.Run(() => TerminalCommandEnvironment.EffectivePath, ct);
            var currentPath = TerminalCommandEnvironment.PathIdentity(launchPath);
            var shellOnly = pane?.Buffer?.ShellLaunchToken is not null && await Task.Run(() => session?.CanUseShellLaunchBridge() == true, ct);
            var reusable = AgentLaunch.CanReuse(tab?.InternalContent is null && pane is not null, StillValid(),
                shellOnly && pane?.Buffer?.ShellLaunchToken == pane?.ShellLaunchToken && pane?.Profile is TerminalProfile.PowerShell or TerminalProfile.PowerShell7,
                pane?.EnvironmentPathAtStart == currentPath, busy,
                environment, target.Environment);
            if (reusable && pane?.Buffer is { } buffer && session is not null)
            {
                var outcome = await ShellLaunchBridge.RequestAsync(pane.ShellLaunchToken, buffer, session, AgentLaunch.PowerShellInput(target), StillValid, ct);
                if (outcome == "accepted")
                {
                    if (_windowClosed) return;
                    pane.HasUserInput = true;
                    tab!.CustomTitle = target.Definition.Name; RebuildTabStrip(); pane.View.Focus(); return;
                }
                if (outcome != "refused") throw new IOException("Agent launch could not be confirmed. Check the current terminal before trying again.");
            }
            if (_windowClosed) return;
            var directory = pane?.CurrentDirectory;
            if (target.Environment == "Windows")
                directory = environment == "Windows" && await Task.Run(() => directory is not null && Directory.Exists(directory), ct) ? directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            else
            {
                // Preserve only paths from the same explicitly identified Linux environment.
                directory = environment == target.Environment && directory is not null && await Task.Run(() => Directory.Exists(directory), ct) ? directory : null;
            }
            ct.ThrowIfCancellationRequested();
            if (_windowClosed) return;
            var command = target.Environment == "Windows" ? AgentLaunch.WindowsCommand(target, launchPath) : AgentLaunch.WslCommand(target, directory);
            var newPane = CreatePane(target.Environment == "Windows" ? TerminalProfile.PowerShell : TerminalProfile.Wsl);
            if (target.Environment != "Windows") newPane.WslDistribution = target.Environment;
            var newTab = new TerminalTab(newPane) { CustomTitle = target.Definition.Name };
            _tabs.Add(newTab); ShowTab(newTab); DismissStartupDirectoryPicker(false);
            var ready = new TaskCompletionSource<ConPtySession?>(TaskCreationOptions.RunContinuationsAsynchronously);
            StartPaneCore(newPane, target.Environment == "Windows" ? directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), false, true, command, s => ready.TrySetResult(s));
            if (await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), ct) is null)
            {
                if (_windowClosed || !_tabs.Contains(newTab)) return;
                throw new IOException("The agent terminal could not be started.");
            }
            if (!_windowClosed && _tabs.Contains(newTab)) newPane.View.Focus();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("AI launch {0}: {1}", target.Definition.Id, ex.GetType().Name);
            if (!_windowClosed) UiText.Show(this, ex is IOException ? ex.Message : "The agent could not be launched. Other terminals are unaffected.", "Launch Agent");
        }
        finally
        {
            manager.End(target.Definition.Id, target.Environment); _agentLaunching = false;
            if (!_windowClosed) RebuildAgentLaunchMenu();
        }
    }

    private void StopAiLaunch()
    {
        _aiLaunchLifetime?.Cancel();
        if (_aiManager is not null) _aiManager.Changed -= AiMenuChanged;
        UiText.Changed -= AiMenuChanged;
        if (_aiEnvironmentHook is not null) _aiEnvironmentSource?.RemoveHook(_aiEnvironmentHook);
    }
}
