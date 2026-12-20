using System.IO;
using RtlTerminal;
using RtlTerminal.AI;
using RtlTerminal.Skills;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static async Task CheckHelperInstallationPolicy()
    {
        var root = Directory.CreateTempSubdirectory("rtl-helper-policy-").FullName;
        var calls = 0;
        try
        {
            var probe = new DoctorToolProbe((_, _, _, _) => throw new Exception("Policy denial must precede process execution."), () => root, () => root, false);
            var detector = new ToolDetectionService(probe, Path.Combine(root, "cache"), () => root);
            var service = new ToolInstallationService(detector, Path.Combine(root, "tools"),
                downloadFactory: () => throw new Exception("Policy denial must precede download."),
                publishPaths: _ => throw new Exception("Policy denial must precede PATH changes."));
            async Task Denied(Func<Task> operation)
            {
                try { await operation(); throw new Exception("A user-managed application crossed the install boundary."); }
                catch (NotSupportedException) { }
            }
            foreach (var id in new[] { "godot", "blender", "libreoffice" })
            {
                var tool = ToolRegistry.Find(id)!;
                if (tool.CanInstallOnWindows || ToolInstallationPolicy.IsHelper(tool)) throw new Exception("Full application advertised automatic installation.");
                var dependency = new PackDependency("system-tool/" + id, "system-tool/" + id, tool.Name, "", [], null, "", SkillRequirementState.Missing);
                if (SkillPackDependencies.CanInstall(dependency, null) || !SkillPackDependencies.Describe(dependency, null).Contains("Install manually"))
                    throw new Exception("Pack eligibility ignored the positive helper list.");
                if (new SkillDependencyOption(new(dependency.Id, tool.Name, false, SkillRequirementState.Missing, ""), tool, "").CanInstall)
                    throw new Exception("Individual skill eligibility ignored helper policy.");
                await Denied(() => service.PlanAsync(tool, "Windows", root, default));
                var forged = new ToolInstallationPlan(tool, "Windows", "User", tool.Website, null,
                    new(Guid.NewGuid(), "winget.exe", ["install", "--id", "forged.application"], root, "Windows", "Installing", "WinGet"), false);
                await Denied(() => service.InstallAsync(forged, (_, _) => { calls++; throw new Exception("Application command executed."); }, null, default));
                await Denied(() => new SkillPackDependencies().InstallAsync(dependency, null, (_, _) => { calls++; throw new Exception(); }, null, default));
            }
            if (ToolInstallationPolicy.IsHelper(ToolRegistry.Find("node")! with { Package = ToolRegistry.Find("libreoffice")!.Package }))
                throw new Exception("A forged helper definition was accepted.");
            foreach (var id in new[] { "system-tool/unity", "system-tool/unknown", "node-package/blender", "python-package/godot", "system-tool/chromium" })
            {
                if (ToolInstallationPolicy.IsHelperPackage(id) || SkillPackDependencies.CanInstall(new(id, id, id, "", [], null, "", SkillRequirementState.Missing), null))
                    throw new Exception("Unreviewed dependency metadata conferred install permission.");
                await Denied(() => new ScopedPackageInstaller().InstallAsync(new(id, "", null, "hyperframes"), (_, _) => { calls++; throw new Exception(); }, default));
            }
            foreach (var id in new[] { "node", "python", "ffmpeg", "ffprobe", "jq" })
                if (!ToolRegistry.Find(id)!.CanInstallOnWindows) throw new Exception("Reviewed helper lost its installation provider.");
            if (calls != 0 || Directory.Exists(Path.Combine(root, "tools"))) throw new Exception("Denied plans caused side effects.");
            var active = 0; var peak = 0;
            var bounded = new SkillRequirementService(testProbe: async (_, _, _, token) =>
            {
                var count = Interlocked.Increment(ref active);
                int observed;
                do { observed = peak; } while (count > observed && Interlocked.CompareExchange(ref peak, count, observed) != observed);
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token); throw new Exception("Unbounded check completed unexpectedly."); }
                finally { Interlocked.Decrement(ref active); }
            }, checkDeadline: TimeSpan.FromMilliseconds(100));
            var metadata = System.Text.Json.JsonSerializer.SerializeToElement(new { dependencies = new {
                required = new[] { "runtime/node", "runtime/python", "system-tool/ffmpeg", "system-tool/ffprobe", "system-tool/godot" }
                    .Select(id => new { id, name = id, versionConstraint = "" }), optional = Array.Empty<string>() } });
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var timed = await bounded.CheckAsync(new(metadata), null, default);
            if (peak != 3 || active != 0 || timed.Length != 5 || timed.Any(r => r.State != SkillRequirementState.Unknown) || clock.Elapsed > TimeSpan.FromSeconds(5))
                throw new Exception("Requirement checking lost its bounded concurrency, timeout or honest unknown result.");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await bounded.CheckAsync(new(metadata), null, cancelled.Token); throw new Exception("External cancellation ignored."); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS requirement check deadline, three bounded probes, timeout-to-Unknown and external cancellation");
            Console.WriteLine("PASS helper-only policy at registry, individual, pack, scoped and final plan execution boundaries; full apps/forged metadata denied without side effects");
        }
        finally { Directory.Delete(root, true); }
    }
}
