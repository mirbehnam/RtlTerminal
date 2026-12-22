using System.IO;
using System.Net.Http;

namespace RtlTerminal.AI;

internal sealed class DiagnosticService
{
    private readonly AgentManager agentManager;
    private readonly DoctorCache cache;
    private readonly IDiagnosticCheck[] checks;
    private readonly Func<HttpClient> httpFactory;
    private readonly DoctorToolProbe toolProbe;
    private readonly Func<IReadOnlyList<(string Title, string? EnvironmentPathAtStart)>>? activePanesProvider;
    private readonly SemaphoreSlim concurrencyGate = new(2, 2);

    internal DiagnosticService(
        AgentManager? agentManager = null,
        DoctorCache? cache = null,
        IEnumerable<IDiagnosticCheck>? checks = null,
        Func<HttpClient>? httpFactory = null,
        DoctorToolProbe? toolProbe = null,
        Func<IReadOnlyList<(string Title, string? EnvironmentPathAtStart)>>? activePanesProvider = null)
    {
        this.agentManager = agentManager ?? AgentManager.Shared;
        this.cache = cache ?? new DoctorCache();
        this.httpFactory = httpFactory ?? (() => new HttpClient());
        this.toolProbe = toolProbe ?? new DoctorToolProbe();
        this.activePanesProvider = activePanesProvider;
        this.checks = checks?.ToArray() ?? CreateDefaultChecks();
    }

    internal static IDiagnosticCheck[] CreateDefaultChecks() =>
    [
        new SystemEnvironmentCheck(),
        new ShellEnvironmentCheck(),
        new WslEnvironmentCheck(),
        new AiAgentsDiagnosticCheck(),
        new DevelopmentRuntimesCheck(),
        new DevelopmentToolsCheck(),
        new MediaToolsHealthCheck(),
        new PackageManagersCheck(),
        new PathEnvironmentCheck(),
        new DependenciesCheck(),
        new NetworkDiagnosticCheck(),
        new PermissionsCheck(),
        new ConfigurationCheck(),
        new CodexDaemonCheck(),
        new OpenCodeRepairCheck(),
        new TerminalIntegrationCheck(),
        new SuggestedToolsCheck()
    ];

    internal async Task<DiagnosticReportSnapshot?> LoadCachedAsync(string environment, CancellationToken ct) =>
        await cache.GetAsync(environment, ct).ConfigureAwait(false);

    internal Task InvalidateAsync(string environment, CancellationToken ct = default) =>
        cache.InvalidateEnvironmentAsync(environment, ct);

    internal async Task<DiagnosticReportSnapshot> ScanAsync(
        string environment,
        DiagnosticScanMode mode,
        string workingDirectory,
        IProgress<DiagnosticProgress>? progress = null,
        CancellationToken ct = default)
    {
        Interlocked.Increment(ref AiActivity.DoctorScans);
        var started = DateTimeOffset.UtcNow;
        var context = new DiagnosticContext
        {
            Environment = environment,
            Mode = mode,
            WorkingDirectory = workingDirectory,
            AgentManager = agentManager,
            ToolProbe = toolProbe,
            HttpFactory = httpFactory,
            ActivePanesProvider = activePanesProvider
        };

        // Pre-populate snapshots from cache so dependency checks work even if AiAgents check runs alongside others.
        var cachedAgents = await agentManager.CachedAsync(environment, ct).ConfigureAwait(false);
        context.AgentSnapshots = cachedAgents.ToDictionary(s => s.Id, StringComparer.Ordinal);

        var applicable = checks.Where(c => c.SupportsEnvironment(environment) && (!c.DeepOnly || mode == DiagnosticScanMode.Deep)).ToArray();
        var results = new List<DiagnosticResult>();
        var cancelled = false;

        // Run AI Agents check first so Dependencies, Runtimes, PackageManagers, and PATH have accurate installation provenance.
        var ordered = applicable.OrderBy(c => c.Id == "ai-agents" ? 0 : c.Id is "dependencies" or "path-environment" or "development-runtimes" or "package-managers" ? 2 : 1).ToArray();
        int completed = 0;

        foreach (var check in ordered)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                results.Add(new(
                    check.Id + ".cancelled", check.Id, check.Category, environment, DiagnosticStatus.Cancelled,
                    check.Title, "Scan was cancelled before this check ran.", CheckedAt: DateTimeOffset.UtcNow));
                continue;
            }

            progress?.Report(new(completed, ordered.Length, check.Title, results.ToArray()));
            var checkResults = await RunCheckIsolatedAsync(check, context, ct).ConfigureAwait(false);
            results.AddRange(checkResults);
            if (checkResults.Any(r => r.Status == DiagnosticStatus.Cancelled) && ct.IsCancellationRequested)
                cancelled = true;
            completed++;
            progress?.Report(new(completed, ordered.Length, check.Title, results.ToArray()));
        }

        var snapshot = new DiagnosticReportSnapshot(
            environment, mode, started, DateTimeOffset.UtcNow, cancelled, results.ToArray());

        if (!cancelled)
            await cache.SaveAsync(snapshot, CancellationToken.None).ConfigureAwait(false);

        return snapshot;
    }

    internal async Task<IReadOnlyList<DiagnosticResult>> RecheckAsync(
        string environment,
        string[] checkIds,
        DiagnosticScanMode mode,
        string workingDirectory,
        CancellationToken ct = default)
    {
        var context = new DiagnosticContext
        {
            Environment = environment,
            Mode = mode,
            WorkingDirectory = workingDirectory,
            AgentManager = agentManager,
            ToolProbe = toolProbe,
            HttpFactory = httpFactory,
            ActivePanesProvider = activePanesProvider
        };
        var cachedAgents = await agentManager.CachedAsync(environment, ct).ConfigureAwait(false);
        context.AgentSnapshots = cachedAgents.ToDictionary(s => s.Id, StringComparer.Ordinal);

        var targetSet = new HashSet<string>(checkIds, StringComparer.Ordinal);
        var updated = new List<DiagnosticResult>();
        foreach (var check in checks.Where(c => targetSet.Contains(c.Id) && c.SupportsEnvironment(environment)))
        {
            ct.ThrowIfCancellationRequested();
            updated.AddRange(await RunCheckIsolatedAsync(check, context, ct).ConfigureAwait(false));
        }
        return updated;
    }

    /// <summary>
    /// Reusable requirement-evaluation API for AI Setup Doctor and future AI Hub modules
    /// (Skills, Skill Packs, MCP Servers).
    /// </summary>
    internal async Task<IReadOnlyList<DiagnosticResult>> EvaluateRequirementsAsync(
        IEnumerable<DiagnosticRequirement> requirements,
        string environment,
        DiagnosticScanMode mode,
        string workingDirectory,
        CancellationToken ct = default)
    {
        var context = new DiagnosticContext
        {
            Environment = environment,
            Mode = mode,
            WorkingDirectory = workingDirectory,
            AgentManager = agentManager,
            ToolProbe = toolProbe,
            HttpFactory = httpFactory,
            ActivePanesProvider = activePanesProvider
        };
        return await EvaluateRequirementsCoreAsync(requirements, context, "dependencies", ct).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<DiagnosticResult>> EvaluateRequirementsCoreAsync(
        IEnumerable<DiagnosticRequirement> requirements,
        DiagnosticContext context,
        string checkId,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var results = new List<DiagnosticResult>();

        foreach (var req in requirements)
        {
            ct.ThrowIfCancellationRequested();
            if (req.SupportedEnvironments is { Length: > 0 } envs &&
                !envs.Contains(context.Environment, StringComparer.OrdinalIgnoreCase))
            {
                results.Add(new(req.Id, checkId, DiagnosticCategory.Dependencies, context.Environment,
                    DiagnosticStatus.NotApplicable, req.DisplayName,
                    $"Not required in {context.Environment}.",
                    Details: req.Reason, AffectedComponent: req.RequiredBy, Importance: req.Importance, CheckedAt: now));
                continue;
            }

            if (context.Environment != "Windows" && !deep)
            {
                results.Add(new(req.Id, checkId, DiagnosticCategory.Dependencies, context.Environment,
                    DiagnosticStatus.NotChecked, req.DisplayName,
                    "WSL prerequisite check skipped in Quick Scan.",
                    Details: req.Reason, AffectedComponent: req.RequiredBy, Importance: req.Importance, CheckedAt: now));
                continue;
            }

            var probe = await context.ToolProbe.ProbeAsync(
                req.ToolId, context.Environment, deep || req.MinimumVersion is not null && context.Environment == "Windows", req.MinimumVersion, ct).ConfigureAwait(false);

            DiagnosticStatus status;
            string summary;
            if (probe.AccessDenied)
            {
                status = req.Importance == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning;
                summary = $"{req.DisplayName} encountered an access error ({probe.Error ?? "Access denied"}).";
            }
            else if (probe.TimedOut)
            {
                status = DiagnosticStatus.Unknown;
                summary = $"{req.DisplayName} probe timed out.";
            }
            else if (probe.Found && probe.Runnable)
            {
                if (probe.MeetsMinimumVersion == false)
                {
                    status = req.Importance == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning;
                    summary = $"{req.DisplayName} version {probe.Version} is below recommended {req.MinimumVersion}.";
                }
                else
                {
                    status = DiagnosticStatus.Passed;
                    summary = $"{req.DisplayName} satisfied{(probe.Version is not null ? " (" + probe.Version + ")" : "")}.";
                }
            }
            else if (probe.Found)
            {
                status = DiagnosticStatus.Warning;
                summary = $"{req.DisplayName} exists at {probe.Path} but failed verification ({probe.Error ?? "error"}).";
            }
            else
            {
                status = req.Importance switch
                {
                    DependencyImportance.Required => DiagnosticStatus.Failed,
                    DependencyImportance.Recommended => DiagnosticStatus.Warning,
                    _ => DiagnosticStatus.Optional
                };
                summary = req.Importance == DependencyImportance.Optional
                    ? $"{req.DisplayName} is not installed (optional)."
                    : $"{req.DisplayName} is missing ({req.Importance.ToString().ToLowerInvariant()}).";
            }

            results.Add(new(
                Id: req.Id,
                CheckId: checkId,
                Category: DiagnosticCategory.Dependencies,
                Environment: context.Environment,
                Status: status,
                Title: req.DisplayName,
                Summary: summary,
                Details: req.Reason + (req.MinimumVersion is not null ? $"\nMinimum version: {req.MinimumVersion}" : ""),
                Impact: status is DiagnosticStatus.Failed or DiagnosticStatus.Warning ? req.Reason : null,
                AffectedComponent: req.RequiredBy,
                Importance: req.Importance,
                CheckedAt: now,
                TargetPath: probe.Path,
                Version: probe.Version));
        }

        return results;
    }

    internal async Task<(bool Success, string Message)> ApplyInternalRemediationAsync(
        DiagnosticRemediation remediation,
        string environment,
        CancellationToken ct)
    {
        if (remediation.Kind == DiagnosticRemediationKind.InternalRepair && remediation.Apply is not null)
        {
            if (environment != "Windows") return (false, "This repair applies only to Windows.");
            var message = await remediation.Apply(ct).ConfigureAwait(false);
            await cache.InvalidateEnvironmentAsync(environment, ct).ConfigureAwait(false);
            if (remediation.RefreshAgents) await agentManager.RefreshLocalAsync(true, ct).ConfigureAwait(false);
            return (true, message);
        }
        if (remediation.Kind != DiagnosticRemediationKind.EnvironmentRefresh)
            throw new NotSupportedException("Only internal non-destructive remediations can run without a terminal confirmation.");
        if (environment != "Windows")
            return (false, "Environment refresh applies to the Windows host process.");

        var outcome = await Task.Run(DoctorToolProbe.RefreshWindowsProcessEnvironment, ct).ConfigureAwait(false);
        await cache.InvalidateEnvironmentAsync(environment, ct).ConfigureAwait(false);
        await Task.Run(() => agentManager.RefreshLocalAsync(true, ct), ct).ConfigureAwait(false);
        return (true, outcome.Summary);
    }

    private async Task<IReadOnlyList<DiagnosticResult>> RunCheckIsolatedAsync(
        IDiagnosticCheck check,
        DiagnosticContext context,
        CancellationToken ct)
    {
        await concurrencyGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var checkTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            checkTimeout.CancelAfter(TimeSpan.FromSeconds(25));
            return await check.RunAsync(context, checkTimeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return
            [
                new(check.Id + ".cancelled", check.Id, check.Category, context.Environment, DiagnosticStatus.Cancelled,
                    check.Title, "Check was cancelled.", CheckedAt: DateTimeOffset.UtcNow)
            ];
        }
        catch (OperationCanceledException)
        {
            return
            [
                new(check.Id + ".timeout", check.Id, check.Category, context.Environment, DiagnosticStatus.Unknown,
                    check.Title, "Diagnostic check timed out after 25 seconds.",
                    Details: "Other independent checks continued normally.",
                    CheckedAt: DateTimeOffset.UtcNow)
            ];
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Doctor check {0}: {1}", check.Id, ex.GetType().Name);
            return
            [
                new(check.Id + ".error", check.Id, check.Category, context.Environment, DiagnosticStatus.Unknown,
                    check.Title, $"Check could not complete ({ex.GetType().Name}).",
                    Details: DoctorPrivacy.Sanitize(ex.Message),
                    CheckedAt: DateTimeOffset.UtcNow)
            ];
        }
        finally
        {
            concurrencyGate.Release();
        }
    }
}
