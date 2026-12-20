using System.IO;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    private sealed class PathRepairAgentProvider(AgentDefinition definition, Action detected) : IAgentProvider
    {
        public AgentDefinition Definition => definition;
        public Task<AgentSnapshot> DetectAsync(string environment, string? custom, CancellationToken ct)
        { detected(); return Task.FromResult(new AgentSnapshot(definition.Id, environment, AgentState.NotInstalled, [], DateTimeOffset.UtcNow)); }
    }
    private static async Task CheckDoctorPathCompletion()
    {
        long elapsed = 0; var sends = 0;
        EnvironmentChangeNotification.Notify(Enumerable.Range(1, 500).Select(i => (IntPtr)i), () => elapsed,
            (_, timeout) => { if (timeout > 50 || timeout == 0) throw new Exception("Unbounded recipient timeout."); elapsed += timeout; sends++; });
        if (elapsed != 1000 || sends != 20) throw new Exception("Hung windows multiplied the environment notification deadline.");
        elapsed = 990; sends = 0;
        EnvironmentChangeNotification.Notify([(IntPtr)1, (IntPtr)2], () => elapsed,
            (_, timeout) => { if (timeout != 10) throw new Exception("Final notification exceeded remaining budget."); elapsed += timeout; sends++; });
        if (sends != 1) throw new Exception("Notification continued after total deadline.");
        var root = Directory.CreateTempSubdirectory("rtl-path-completion-").FullName;
        var detections = 0;
        try
        {
            using var manager = new AgentManager(Path.Combine(root, "agents"), AgentCatalog.All.Select(d => (IAgentProvider)new PathRepairAgentProvider(d, () => detections++)).ToArray());
            var service = new DiagnosticService(manager, new DoctorCache(Path.Combine(root, "doctor")), checks: []);
            var repair = new DiagnosticRemediation("tool-path-test", DiagnosticRemediationKind.InternalRepair, "Add to PATH", "fixture", "Windows", "fixture",
                Apply: _ => Task.FromResult("PATH verified"), RefreshAgents: false);
            var result = await service.ApplyInternalRemediationAsync(repair, "Windows", default);
            if (!result.Success || result.Message != "PATH verified" || detections != 0)
                throw new Exception("A tool PATH repair unnecessarily scanned all agents before finishing.");
            await service.ApplyInternalRemediationAsync(repair with { RefreshAgents = true }, "Windows", default);
            if (detections == 0) throw new Exception("Existing general repairs lost agent refresh behavior.");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try
            {
                await service.ApplyInternalRemediationAsync(repair with { Apply = token => { token.ThrowIfCancellationRequested(); return Task.FromResult(""); } }, "Windows", cancelled.Token);
                throw new Exception("Repair cancellation was hidden.");
            }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS PATH completion: globally bounded hung-window notification, targeted tool refresh, preserved general refresh and cancellation (no PATH writes)");
        }
        finally { Directory.Delete(root, true); }
    }
}
