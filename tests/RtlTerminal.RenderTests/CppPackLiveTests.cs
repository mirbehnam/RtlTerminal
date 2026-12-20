using System.IO;
using System.Reflection;
using System.IO.Compression;
using System.Text.Json;
using RtlTerminal;
using RtlTerminal.Skills;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static async Task InspectCppToolsLive()
    {
        foreach (var id in new[] { "clang", "clang-c", "gpp", "gcc", "cmake", "ninja" })
        {
            var observed = await ToolDetectionService.Shared.ObserveAsync(id, "Windows", true, default, force: true);
            Console.WriteLine($"{ToolRegistry.Find(id)!.Name}: {observed.State}; {observed.Result.Version}; {observed.Result.Path}; needs PATH repair={RtlTerminal.AI.DoctorToolPathRepair.Needed(observed, TerminalCommandEnvironment.EffectivePath)}");
        }
    }
    // Explicit user-requested probe. Never run by an offline or CI test suite.
    private static async Task InspectCppPackLive()
    {
        var archiveMode = Environment.GetCommandLineArgs().Contains("--source-archive");
        var root = Directory.CreateDirectory(Path.GetFullPath(archiveMode ? "artifacts/cpp-pack-archive-review" : "artifacts/cpp-pack-live-review")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        var ct = stop.Token;
        using var catalogService = new SkillCatalogService(Path.Combine(root, "catalog"), channel: SkillCatalogChannel.Current);
        using var lease = catalogService.Acquire();
        var catalog = await catalogService.CachedAsync(ct) ?? await catalogService.RefreshAsync(ct);
        using var transport = new SkillHttpTransport();
        ISkillTransport content = transport;
        if (archiveMode) content = await PrepareCppArchive(catalog.Skills.Single(SkillIntegrity.IsCppSkill), root, transport, ct);
        var userInventory = Environment.GetCommandLineArgs().Contains("--user-inventory");
        var store = userInventory ? new SkillInstallService(content) : new SkillInstallService(content, Path.Combine(root, "inventory"), Path.Combine(root, "home"));
        if (Environment.GetCommandLineArgs().Contains("--cleanup-interrupted"))
            foreach (var record in (await store.ReadAsync(ct)).Where(r => r.State == "Pending" && !Directory.Exists(r.Destination) && !File.Exists(r.Destination)))
            {
                var stage = Path.Combine(Path.GetDirectoryName(record.Destination)!, ".rtl-stage-" + record.InstallationId);
                if (Directory.Exists(stage)) throw new IOException("Inspect and remove the owned diagnostic staging directory first.");
                await store.ForgetMissingAsync(record, ct);
            }
        using var controller = new SkillLibraryController(catalogService, store);
        typeof(SkillLibraryController).GetProperty("Catalog", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(controller, catalog);
        var dependencies = new InspectOnlyPackDependencies();
        var filesOnly = Environment.GetCommandLineArgs().Contains("--files-only");
        var compiler = await ToolDetectionService.Shared.ObserveAsync("clang", "Windows", true, ct, force: true);
        Console.WriteLine($"Compiler probe: {compiler.State}; {compiler.Result.Version}; {compiler.Result.Path}");
        var plan = await controller.PreviewPackAsync("cpp-video-animation-production", userInventory ? null : project, ct, dependencies, filesOnly);
        Console.WriteLine($"Catalog {catalog.Version}, commit {catalog.Bundle.Commit}, filesOnly={filesOnly}");
        foreach (var dependency in plan.Dependencies)
            Console.WriteLine($"Requirement {dependency.Id}: {dependency.State}; {dependency.Detail}; automatic installation permitted={false}");
        foreach (var item in plan.Skills)
        {
            Console.WriteLine($"Preview {item.Entry.Id}: installed={item.Installed}; error={item.Error ?? "none"}; destinations={item.Targets.Length}");
            foreach (var target in item.Targets.Where(t => t.Error is not null)) Console.WriteLine($"  Destination {target.Target.AgentName}: {target.Error}");
        }
        if (Environment.GetCommandLineArgs().Contains("--requirements-only")) return;
        var counts = new Dictionary<string, int>();
        var gate = new object();
        controller.Changed += () =>
        {
            lock (gate)
            {
                var key = controller.Progress?.Split('·')[0].Trim();
                if (key is not null)
                {
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                    if (counts[key] % 100 == 0) Console.WriteLine($"File progress {key}: {counts[key]}");
                }
            }
        };
        var result = await controller.InstallPackAsync(plan, new LivePackProgress(), ct, dependencies);
        var report = JsonSerializer.Serialize(new { catalog = catalog.Version, commit = catalog.Bundle.Commit, project,
            filesOnly, requirements = plan.Dependencies.Select(d => new { d.Id, state = d.State.ToString(), d.Detail }), result }, SkillJson.Options);
        await File.WriteAllTextAsync(Path.Combine(root, filesOnly ? "files-only-result.json" : "requirements-result.json"), report, ct);
        foreach (var item in result.Skills)
        {
            Console.WriteLine($"Result {item.SkillId}: success={item.Success}; {item.Message}");
            foreach (var target in item.Targets) Console.WriteLine($"  {target.Target.AgentName}: {target.Success}; {target.Message}");
        }
        foreach (var record in await store.ReadAsync(ct)) await store.VerifyAsync(record, ct);
        Console.WriteLine($"Inventory verified in {root}. Cancelled={result.Cancelled}");
        if (result.Cancelled || result.Skills.Any(s => !s.Success)) Environment.ExitCode = 1;
    }
    // Optional manual source acquisition for diagnosis. Does not change production
    // origins or install providers. Entries are read by pinned manifest identity,
    // never extracted to archive-supplied paths, and are verified again by the store.
    private static async Task<ISkillTransport> PrepareCppArchive(SkillEntry skill, string root, ISkillTransport fallback, CancellationToken ct)
    {
        var path = Path.Combine(root, "pinned-source.zip");
        using (var downloads = new RtlTerminal.Downloads.DownloadService())
        await using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
        {
            Console.WriteLine("Manual diagnostic acquisition of pinned C++ source archive; no source code will execute.");
            var request = new RtlTerminal.Downloads.DownloadRequest(new("https://codeload.github.com/petergpt/cpp-3d-styles/zip/" + skill.Revision),
                new("cpp-diagnostic-only", ["codeload.github.com"]), 128 * 1024 * 1024);
            await downloads.TransferAsync(request, output, null, null, ct);
        }
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(path);
        var prefix = "cpp-3d-styles-" + skill.Revision + "/";
        if (archive.Entries.Count > 10000) throw new InvalidDataException("Unexpected source archive size.");
        var files = skill.Integrity.Array("manifest").Select(f => (Path: skill.Source.Text("path") + "/" + f.Text("path"),
            Size: f.GetProperty("size").GetInt64(), Hash: f.Text("sha256"))).ToList();
        var license = skill.Data.GetProperty("license");
        if (!files.Any(f => f.Path == license.Text("path")))
            files.Add((license.Text("path"), -1, license.Text("evidenceHash")));
        long total = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested(); SkillIntegrity.SafePath(file.Path);
            var entry = archive.GetEntry(prefix + file.Path) ?? throw new InvalidDataException("Pinned archive file is absent.");
            if (entry.Length > SkillIntegrity.FileLimit(skill) || file.Size >= 0 && file.Size != entry.Length ||
                (total += entry.Length) > SkillIntegrity.TotalLimit(skill)) throw new InvalidDataException("Archive content limit.");
            using var input = entry.Open(); var bytes = new byte[checked((int)entry.Length)];
            await input.ReadExactlyAsync(bytes, ct);
            if (SkillIntegrity.Hash(bytes) != file.Hash) throw new InvalidDataException("Pinned source hash mismatch.");
            var raw = "https://raw.githubusercontent.com/petergpt/cpp-3d-styles/" + skill.Revision + "/" + file.Path;
            contents.Add(new Uri(raw).AbsoluteUri, bytes);
        }
        Console.WriteLine($"Verified actual pinned source: {contents.Count} files including license; {total} bytes.");
        return new DiagnosticSourceTransport(contents, fallback);
    }
    private sealed class DiagnosticSourceTransport(Dictionary<string, byte[]> content, ISkillTransport fallback) : ISkillTransport
    {
        public Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (!content.TryGetValue(uri.AbsoluteUri, out var bytes)) return fallback.GetAsync(uri, maximumBytes, etag, modified, ct);
            if (bytes.Length > maximumBytes) throw new InvalidDataException("Diagnostic transport bound.");
            return Task.FromResult(new SkillResponse(bytes));
        }
    }
    private sealed class InspectOnlyPackDependencies : SkillPackDependencies
    {
        internal override Task<bool> InstallAsync(PackDependency dependency, string? project, TerminalCommandHost host,
            IProgress<ToolOperationProgress>? progress, CancellationToken ct)
        {
            Console.WriteLine($"Tool installation skipped during diagnosis: {dependency.Id}");
            return Task.FromResult(false);
        }
    }
    private sealed class LivePackProgress : IProgress<PackInstallProgress>
    {
        public void Report(PackInstallProgress value) => Console.WriteLine($"{value.Key}: {value.Stage}; {value.Detail}");
    }
}
