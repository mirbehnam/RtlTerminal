using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static SkillBundle SkillFixture() => JsonSerializer.Deserialize<SkillBundle>(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "native-bundle.json")), SkillJson.Options)!;
    // Explicit, opt-in manual probe only; never invoked by any automated suite.
    private static async Task InstallUserSampleSkill()
    {
        using var service = new SkillCatalogService(Path.GetFullPath("artifacts/skill-library-live-cache")); using var lease = service.Acquire();
        var catalog = await service.RefreshAsync(CancellationToken.None);
        using var http = new SkillHttpTransport(); var installs = new SkillInstallService(http);
        var agent = await RtlTerminal.AI.AgentManager.Shared.DetectAsync("codex", "Windows", null, CancellationToken.None);
        if (!agent.Installations.Any(i => i.Runnable)) throw new Exception("Codex could not be verified; sample was not installed.");
        var skill = catalog.Skills.Single(s => s.Name == "frontend-design");
        var target = installs.Target("codex") ?? throw new Exception("Custom Codex root is unsupported.");
        var existing = (await installs.ReadAsync(CancellationToken.None)).FirstOrDefault(r => r.SkillId == skill.Id && r.AgentId == "codex" && r.Scope == "User");
        var record = existing ?? await installs.InstallAsync(skill, target, catalog.Version, CancellationToken.None);
        await installs.VerifyAsync(record, CancellationToken.None);
        Console.WriteLine("PASS user-requested persistent sample: " + record.SkillId + " Â· Codex Â· Global Â· " + record.Destination);
    }
    private static async Task CheckLiveSkillCatalog()
    {
        var directory = Path.GetFullPath("artifacts/skill-library-live-cache");
        using var service = new SkillCatalogService(directory, channel: Environment.GetCommandLineArgs().Contains("--review-godot-pack") ? SkillCatalogChannel.Current : SkillCatalogChannel.Legacy); using var lease = service.Acquire();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var catalog = await service.RefreshAsync(CancellationToken.None);
        Console.WriteLine($"PASS live immutable catalog {catalog.Version}, {catalog.Skills.Length} skills, {catalog.Packs.Length} packs, {catalog.Sources.Length} sources, commit {catalog.Bundle.Commit}; {watch.Elapsed.TotalMilliseconds:F1} ms");
        if (Environment.GetCommandLineArgs().Contains("--review-godot-pack"))
        {
            foreach (var pack in catalog.Packs.Where(p => p.Text("id").Contains("godot", StringComparison.OrdinalIgnoreCase)))
            {
                var members = pack.Array("skills").Select(id => catalog.Skills.Single(s => s.Id == id.GetString())).ToArray();
                Console.WriteLine(pack.Text("id") + ": " + string.Join(", ", members.Select(s => s.DisplayName)));
                if (pack.Text("name").Contains("Game Development", StringComparison.OrdinalIgnoreCase) && members.Any(s => s.Name.Contains("phaser", StringComparison.OrdinalIgnoreCase)))
                    throw new Exception("The current Godot game development pack still contains Phaser.");
            }
            if (catalog.Bundle.Channel != SkillCatalogChannel.Current) throw new Exception("Inspected the wrong catalog channel.");
            return;
        }
        var requests = SkillActivity.NetworkRequests; await service.RefreshAsync(CancellationToken.None);
        Console.WriteLine($"PASS repeat refresh uses {SkillActivity.NetworkRequests - requests} request(s), cached bytes preserved");
        var statistics = await service.RepositoryStats.RefreshAsync(catalog.Bundle.Commit, true, CancellationToken.None);
        if (statistics is null) throw new Exception("Live repository statistics unavailable: " + service.RepositoryStats.Error);
        Console.WriteLine($"PASS live repository statistics: {statistics.Repositories.Length} repositories, commit {statistics.Bundle.Commit}, seed={statistics.Bundle.Seed}");
        if (Environment.GetCommandLineArgs().Contains("--skill-install-live"))
        {
            var root = Path.Combine(Path.GetTempPath(), "rtl-skills-live-install-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var transport = new SkillHttpTransport();
                var installs = new SkillInstallService(transport, Path.Combine(root, "data"), Path.Combine(root, "home"));
                var skill = catalog.Skills.First(s => s.Name == "frontend-design" && SkillInstallService.BlockReason(s) is null);
                var target = installs.Target("claude") ?? throw new Exception("Live fixture requires default Claude configuration.");
                var installed = await installs.InstallAsync(skill, target, catalog.Version, CancellationToken.None);
                await installs.VerifyAsync(installed, CancellationToken.None); await installs.RemoveAsync(installed, CancellationToken.None);
                Console.WriteLine("PASS real pinned upstream skill downloaded, full manifest verified, installed and removed in an isolated temporary home");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
    private static async Task CheckSkillLibrary()
    {
        var fixture = SkillFixture(); var catalog = SkillIntegrity.Validate(fixture);
        CheckLocalProfiles(catalog);
        CheckSkillLibraryUi(fixture);
        CheckSkillLibraryUi(ProfileFixture());
        CheckSkillLibraryUi(CurrentSkillFixture());
        CheckSkillLibraryUi(ExpandedSkillFixture());
        CheckSkillLibraryUi(ChannelFixture());
        await CheckSkillChannels();
        await CheckSkillArchiveAndMediaRecovery();
        await CheckRepositoryStatistics();
        await CheckSkillMaintenance();
        await CheckProfilePlans();
        await CheckSkillPacks(catalog);
        await CheckHelperInstallationPolicy();
        await CheckScopedPackageProviders();
        await CheckSkillDependencyIntegration(catalog, fixture);
        if (catalog.Skills.Length == 0 || catalog.Packs.Length == 0) throw new Exception("Empty native fixture.");
        Console.WriteLine($"PASS immutable native snapshot: {catalog.Skills.Length} skills, {catalog.Packs.Length} packs, {catalog.Sources.Length} sources");
        var corrupt = fixture with { Files = new(fixture.Files) }; corrupt.Files["catalog.json"] = [1, 2, 3];
        try { SkillIntegrity.Validate(corrupt); throw new Exception("Corrupt snapshot accepted"); } catch (InvalidDataException) { }
        if (!catalog.Search("pdf").Any() || catalog.Search("no-such-skill-1234").Any()) throw new Exception("Offline search failure.");
        foreach (var path in new[] { "../outside", "/absolute", "C:/outside", "CON/file", "file. ", "a\\b", "a//b", "a/../b" })
            try { SkillIntegrity.SafePath(path); throw new Exception("Unsafe path accepted: " + path); } catch (InvalidDataException) { }
        var root = Path.Combine(Path.GetTempPath(), "rtl-skills-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var transport = new SkillFixtureTransport(fixture);
            using var service = new SkillCatalogService(root, transport); using var lease = service.Acquire();
            var jobs = Enumerable.Range(0, 5).Select(_ => service.RefreshAsync(CancellationToken.None)).ToArray();
            await Task.WhenAll(jobs);
            if (transport.Resolutions != 1) throw new Exception("Concurrent refreshes were not coalesced.");
            var requests = transport.Requests;
            var cached = await service.CachedAsync(CancellationToken.None);
            if (requests != transport.Requests || cached?.ContentId != catalog.ContentId) throw new Exception("Memory cache failure.");
            using var offline = new SkillCatalogService(root, new SkillFixtureTransport(fixture) { Fail = true });
            if ((await offline.CachedAsync(CancellationToken.None))?.ContentId != catalog.ContentId) throw new Exception("Persistent offline cache failure.");
            transport.Fail = true;
            try { await service.RefreshAsync(CancellationToken.None); throw new Exception("Expected offline failure."); } catch (System.Net.Http.HttpRequestException) { }
            if (service.Memory?.ContentId != catalog.ContentId) throw new Exception("Refresh lost last known good.");
            Console.WriteLine("PASS snapshot corruption rejection, path safety, offline search, single-flight refresh, memory/persistent cache and failed-refresh preservation");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        await CheckSkillInstall(catalog);
        await CheckSkillCacheFaults(fixture);
        var requirementsNode = JsonNode.Parse(catalog.Skills[0].Data.GetRawText())!;
        requirementsNode["dependencies"]!["required"] = JsonSerializer.SerializeToNode(new[] {
            new { id = "runtime/git", name = "Git", versionConstraint = (string?)null },
            new { id = "runtime/python", name = "Python", versionConstraint = (string?)null },
            new { id = "external-service/openai-api", name = "OpenAI API", versionConstraint = (string?)null } });
        requirementsNode["dependencies"]!["optional"] = new JsonArray();
        var probes = 0;
        var checker = new SkillRequirementService(testProbe: (tool, _, _, ct) =>
        {
            probes++; ct.ThrowIfCancellationRequested();
            return Task.FromResult(new RtlTerminal.AI.DoctorToolProbeResult(tool, tool, "Windows", tool == "git", tool == "git", null, "2.47.0", []));
        });
        var checks = await checker.CheckAsync(new SkillEntry(SkillJson.Parse(Encoding.UTF8.GetBytes(requirementsNode.ToJsonString()))), null, CancellationToken.None);
        if (probes != 2 || checks[0].State != SkillRequirementState.Passed || checks[1].State != SkillRequirementState.Missing || checks[2].State != SkillRequirementState.Unknown || SkillRequirementService.CheckVersion("1.0.0", ">=2.0.0") != SkillRequirementState.Outdated)
            throw new Exception("Requirement states conflated verified, missing or unverifiable dependencies.");
        Console.WriteLine("PASS mapped read-only requirements, green/red/unknown distinction, version constraints and no external-service authentication probes");
    }
    private static async Task CheckSkillDependencyIntegration(SkillCatalog catalog, SkillBundle fixture)
    {
        var root = Path.Combine(Path.GetTempPath(), "rtl-skill-deps-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "winget.exe"), "not executed");
            var probe = new RtlTerminal.AI.DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "1.0.0", false)), () => root, () => root, false);
            var detector = new RtlTerminal.Tools.ToolDetectionService(probe, Path.Combine(root, "cache"), () => root);
            var requirements = new SkillRequirementService(testProbe: (tool, run, minimum, ct) => detector.ProbeAsync(tool, "Windows", run, minimum, ct));
            var installer = new SkillDependencyInstaller(requirements, new RtlTerminal.Tools.ToolInstallationService(detector, Path.Combine(root, "tools")));
            var node = JsonNode.Parse(catalog.Skills[0].Data.GetRawText())!;
            node["dependencies"] = JsonNode.Parse("""{"required":[{"id":"system-tool/ffmpeg","name":"FFmpeg","versionConstraint":""},{"id":"system-tool/ffprobe","name":"FFprobe","versionConstraint":""}],"optional":[]}""");
            var entry = new SkillEntry(JsonSerializer.SerializeToElement(node));
            var plan = await installer.PrepareAsync(entry, null, ["system-tool/ffmpeg", "system-tool/ffprobe"], default);
            if (plan.Installations.Length != 1 || plan.Installations[0].Tool.Package.Id != "ffmpeg-distribution") throw new Exception("Skill dependencies duplicated a shared package.");
            var none = await installer.PrepareAsync(entry, null, [], default);
            var commands = 0;
            var missingRuntime = await installer.InstallAsync(entry, null, none, (_, _) => { commands++; throw new Exception("Unapproved command"); }, null, default);
            if (missingRuntime.Any(r => r.State == SkillRequirementState.Passed)) throw new Exception("Missing required runtime was incorrectly marked ready.");
            if (commands != 0) throw new Exception("An unselected tool was installed.");
            await installer.InstallAsync(entry, null, plan, async (_, ct) =>
            {
                commands++;
                await File.WriteAllTextAsync(Path.Combine(root, "ffmpeg.exe"), "not executed", ct);
                await File.WriteAllTextAsync(Path.Combine(root, "ffprobe.exe"), "not executed", ct);
                return new RtlTerminal.CommandResult(0, false);
            }, null, default);
            if (commands != 1 || (await installer.CheckAsync(entry, null, default)).Any(o => o.Requirement.State != SkillRequirementState.Passed))
                throw new Exception("Successful shared tool installation was not reverified.");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try { await installer.CheckAsync(entry, null, cancelled.Token); throw new Exception("Dependency cancellation ignored."); } catch (OperationCanceledException) { }
            try { await installer.PrepareAsync(entry, null, ["untrusted/command"], default); throw new Exception("Unmapped dependency accepted."); } catch (InvalidDataException) { }

            Console.WriteLine("PASS shared Skill tool providers, package deduplication, explicit helper consent, visible missing runtimes without a file-copy gate and shared-destination ownership/removal");
        }
        finally { Directory.Delete(root, true); }
    }
    private static SkillBundle RewriteSkillFile(SkillBundle original, string file, Action<JsonNode> edit)
    {
        var files = new Dictionary<string, byte[]>(original.Files);
        var node = JsonNode.Parse(files[file])!; edit(node); files[file] = Encoding.UTF8.GetBytes(node.ToJsonString());
        var snapshot = JsonNode.Parse(original.Snapshot)!;
        foreach (var item in snapshot["files"]!.AsArray())
            if (item!["path"]!.GetValue<string>() == file) { item["bytes"] = files[file].Length; item["sha256"] = SkillIntegrity.Hash(files[file]); }
        var aggregate = string.Concat(snapshot["files"]!.AsArray().OrderBy(f => f!["path"]!.GetValue<string>(), StringComparer.Ordinal).Select(f => f!["path"]!.GetValue<string>() + "\t" + f["sha256"]!.GetValue<string>() + "\n"));
        snapshot["contentId"] = SkillIntegrity.Hash(Encoding.UTF8.GetBytes(aggregate));
        return original with { Files = files, Snapshot = Encoding.UTF8.GetBytes(snapshot.ToJsonString()) };
    }
    private static async Task CheckSkillCacheFaults(SkillBundle fixture)
    {
        foreach (var broken in new[] {
            RewriteSkillFile(fixture, "catalog.json", n => n["schemaVersion"] = 999),
            RewriteSkillFile(fixture, "catalog.json", n => n["skills"]![0]!["category"] = "missing-category"),
            RewriteSkillFile(fixture, "packs.json", n => n["packs"]![0]!["skills"]![0] = "unknown/skill/id"),
            RewriteSkillFile(fixture, "catalog.json", n => n["skills"]![0]!["source"]!["integrity"]!["contentId"] = "sha256:" + new string('0',64)),
            RewriteSkillFile(fixture, "catalog.json", n => n["skills"]![0]!["security"]!["structuralValidation"]!["commit"] = new string('0',40)) })
            try { SkillIntegrity.Validate(broken); throw new Exception("Invalid contract accepted."); } catch (InvalidDataException) { }
        var directory = Path.Combine(Path.GetTempPath(), "rtl-skills-faults-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var orphan = Path.Combine(directory, "catalog-cache.json.tmp-" + Guid.NewGuid().ToString("N"));
            await File.WriteAllTextAsync(orphan, "interrupted write"); File.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddDays(-2));
            var unrelated = Path.Combine(directory, "unrelated.txt"); await File.WriteAllTextAsync(unrelated, "preserve");
            await File.WriteAllBytesAsync(Path.Combine(directory, "catalog-cache.json"), Encoding.UTF8.GetBytes("{broken"));
            await File.WriteAllBytesAsync(Path.Combine(directory, "catalog-cache.backup.json"), JsonSerializer.SerializeToUtf8Bytes(fixture, SkillJson.Options));
            using (var recovered = new SkillCatalogService(directory, new SkillFixtureTransport(fixture) { Fail = true }))
                if ((await recovered.CachedAsync(CancellationToken.None))?.Bundle.Commit != fixture.Commit) throw new Exception("Backup recovery failed.");
            if (File.Exists(orphan) || !File.Exists(unrelated)) throw new Exception("Orphan cache cleanup crossed its ownership boundary.");
            await File.WriteAllTextAsync(Path.Combine(directory, "catalog-cache.json"), "{\"snapshot\":null,\"files\":null,\"commit\":null}");
            using (var recovered = new SkillCatalogService(directory, new SkillFixtureTransport(fixture) { Fail = true }))
                if ((await recovered.CachedAsync(CancellationToken.None))?.Bundle.Commit != fixture.Commit) throw new Exception("Malformed cache envelope prevented backup recovery.");
            var transport = new SkillFixtureTransport(fixture) { Delay = 100 };
            using var shared = new SkillCatalogService(Path.Combine(directory, "shared"), transport);
            var firstLease = shared.Acquire(); using var secondLease = shared.Acquire();
            using var cancelled = new CancellationTokenSource(); var first = shared.RefreshAsync(cancelled.Token); var second = shared.RefreshAsync(CancellationToken.None);
            cancelled.Cancel(); firstLease.Dispose();
            try { await first; throw new Exception("Cancelled waiter completed."); } catch (OperationCanceledException) { }
            var result = await second;
            if (result.Bundle.Commit != fixture.Commit || transport.Resolutions != 1) throw new Exception("One consumer cancelled another's refresh.");
            var before = transport.Requests; await shared.RefreshAsync(CancellationToken.None);
            if (transport.Requests - before != 1) throw new Exception("Unchanged commit redownloaded files.");
            await shared.ClearCacheAsync(CancellationToken.None);
            if (shared.Memory is not null || File.Exists(Path.Combine(directory, "shared", "catalog-cache.json"))) throw new Exception("Cache clear retained active snapshot.");
            Console.WriteLine("PASS unsupported schema, unresolved categories/packs, wrong tree hash, stale review evidence, malformed primary/backup recovery, independent consumer cancellation and unchanged-commit reuse");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    private static async Task CheckSkillInstall(SkillCatalog catalog)
    {
        var root = Path.Combine(Path.GetTempPath(), "rtl-skill-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var bytes = Encoding.UTF8.GetBytes("---\nname: sample\ndescription: controlled test\n---\nTest\n");
            var entry = new { path = "SKILL.md", type = "file", mode = "100644", size = bytes.Length, sha256 = SkillIntegrity.Hash(bytes), target = (string?)null };
            var manifest = SkillJson.Parse(JsonSerializer.SerializeToUtf8Bytes(new[] { entry })).EnumerateArray().ToArray();
            var node = JsonNode.Parse(catalog.Skills[0].Data.GetRawText())!;
            node["name"] = "sample"; node["status"] = "active";
            node["source"]!["path"] = "skills/sample";
            node["source"]!["contentHash"] = SkillIntegrity.Hash(bytes);
            node["license"]!["path"] = "skills/sample/SKILL.md";
            node["source"]!["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root", entryPointHash = SkillIntegrity.Hash(bytes), contentId = SkillIntegrity.TreeHash(manifest), fileCount = 1, totalBytes = bytes.Length, symlinkCount = 0, submoduleCount = 0, manifest = new[] { entry }, externalPathReferences = System.Array.Empty<string>() });
            var skill = new SkillEntry(SkillJson.Parse(Encoding.UTF8.GetBytes(node.ToJsonString())));
            var licensed = node.DeepClone();
            licensed["license"]!["path"] = "LICENSE";
            licensed["license"]!["evidenceHash"] = SkillIntegrity.Hash(bytes);
            licensed["source"]!["integrity"]!["externalPathReferences"] = JsonSerializer.SerializeToNode(new[] { "../reference.md" });
            var licensedSkill = new SkillEntry(JsonSerializer.SerializeToElement(licensed));
            if (SkillInstallService.BlockReason(licensedSkill) is not null) throw new Exception("Pinned external license or reference-only metadata blocked safe installation.");
            var collision = node.DeepClone();
            collision["source"]!["integrity"]!["manifest"] = JsonSerializer.SerializeToNode(new[] { entry, entry with { path = "Folder/a" }, entry with { path = "folder/b" } });
            collision["source"]!["integrity"]!["fileCount"] = 3;
            if (SkillInstallService.BlockReason(new SkillEntry(SkillJson.Parse(Encoding.UTF8.GetBytes(collision.ToJsonString()))))?.Contains("collision", StringComparison.OrdinalIgnoreCase) != true) throw new Exception("Case-insensitive directory collision accepted.");
            var transport = new ContentTransport(bytes);
            var service = new SkillInstallService(transport, Path.Combine(root, "data"), Path.Combine(root, "home"));
            var universal = service.UniversalTargets(licensedSkill);
            if (universal.Select(t => t.AgentId).Distinct().Count() != 6 || !universal.Any(t => t.Root.EndsWith(Path.Combine(".gemini", "config", "skills")))) throw new Exception("Universal planning omitted a reviewed destination.");
            var licensedRecord = await service.InstallAsync(licensedSkill, service.Target("shared")!, "test", default);
            await service.VerifyAsync(licensedRecord, default);
            if (!File.Exists(Path.Combine(licensedRecord.Destination, ".rtl-upstream-license"))) throw new Exception("Pinned external license was not retained.");
            await service.RemoveAsync(licensedRecord, default);
            transport.Corrupt = true;
            try { await service.InstallAsync(licensedSkill, service.Target("shared")!, "test", default); throw new Exception("Corrupt external license installed."); } catch (InvalidDataException) { }
            transport.Corrupt = false;
            foreach (var available in catalog.Skills.Where(e => e.Name is "agent-browser" or "algorithmic-art" or "docx"))
                if (SkillInstallService.BlockReason(available) is { } reason) throw new Exception("Reviewed ordinary skill remains blocked: " + reason);

            var target = service.Target("claude")!;
            if (target is null) throw new Exception("Test requires default CLAUDE_CONFIG_DIR.");
            var installed = await service.InstallAsync(skill, target, "test", CancellationToken.None);
            await service.VerifyAsync(installed, CancellationToken.None);
            if ((await service.ReadAsync(CancellationToken.None)).Length != 1) throw new Exception("Install record missing.");
            try { await service.InstallAsync(skill, target, "test", CancellationToken.None); throw new Exception("Existing directory overwritten."); } catch (InvalidDataException) { }
            var path = Path.Combine(installed.Destination, "SKILL.md");
            await File.AppendAllTextAsync(path, "user change");
            try { await service.RemoveAsync(installed, CancellationToken.None); throw new Exception("Local edits deleted."); } catch (InvalidDataException) { }
            await File.WriteAllBytesAsync(path, bytes);
            await service.RemoveAsync(installed, CancellationToken.None);
            if (Directory.Exists(installed.Destination) || (await service.ReadAsync(CancellationToken.None)).Length != 0 || !Directory.Exists(target.Root)) throw new Exception("Managed removal damaged root or retained files.");
            transport.Corrupt = true;
            try { await service.InstallAsync(skill, target, "test", CancellationToken.None); throw new Exception("Corrupt content installed."); } catch (InvalidDataException) { }
            if (Directory.Exists(installed.Destination) || (await service.ReadAsync(CancellationToken.None)).Length != 0) throw new Exception("Failed install left published content.");
            transport.Corrupt = false; transport.Delay = 100;
            using (var cancel = new CancellationTokenSource(10))
                try { await service.InstallAsync(skill, target, "test", cancel.Token); throw new Exception("Cancelled installation completed."); } catch (OperationCanceledException) { }
            if (Directory.EnumerateDirectories(target.Root).Any()) throw new Exception("Cancelled installation left staging content.");
            transport.Delay = 0;
            var concurrent = new[] { service.InstallAsync(skill, target, "test", CancellationToken.None), service.InstallAsync(skill, target, "test", CancellationToken.None) };
            try { await Task.WhenAll(concurrent); throw new Exception("Concurrent destination conflict was ignored."); } catch (InvalidDataException) { }
            if (concurrent.Count(t => t.IsCompletedSuccessfully) != 1 || (await service.ReadAsync(CancellationToken.None)).Length != 1) throw new Exception("Concurrent mutation corrupted records.");
            await service.RemoveAsync(concurrent.Single(t => t.IsCompletedSuccessfully).GetAwaiter().GetResult(), CancellationToken.None);
            using (var locked = new FileStream(Path.Combine(root, "data", "installed.json.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                try { await service.InstallAsync(skill, target, "test", CancellationToken.None); throw new Exception("Locked inventory was ignored."); } catch (IOException) { }
            if (Directory.Exists(installed.Destination)) throw new Exception("Permission/lock failure changed destination.");
            if (service.Target("unknown-agent") is not null || service.Target("mimo") is null || service.Target("antigravity") is null) throw new Exception("Agent target registry mismatch.");
            var project = Path.Combine(root, "project"); Directory.CreateDirectory(project);
            await File.WriteAllTextAsync(Path.Combine(project, "keep.txt"), "preserve project");
            var projectTarget = service.Target("claude", project)!;
            var projectRecord = await service.InstallAsync(skill, projectTarget, "test", CancellationToken.None);
            if (projectRecord.Scope != "Project" || projectRecord.ProjectDirectory != project || !File.Exists(Path.Combine(project, ".claude", "skills", "sample", "SKILL.md"))) throw new Exception("Project scope was not honored.");
            var sharedFirst = await service.InstallAsync(skill, service.Target("codex", project)!, "test", default);
            var requestsBeforeShare = transport.Requests;
            var sharedSecond = await service.InstallAsync(skill, service.Target("antigravity", project)!, "test", default);
            if (transport.Requests != requestsBeforeShare || sharedFirst.Destination != sharedSecond.Destination) throw new Exception("Shared destinations downloaded twice.");
            await service.RemoveAsync(sharedFirst, default);
            await service.VerifyAsync(sharedSecond, default);
            await service.RemoveAsync(sharedSecond, default);
            if (Directory.Exists(sharedSecond.Destination)) throw new Exception("Final shared owner removal left content.");
            await service.RemoveAsync(projectRecord, CancellationToken.None);
            if (!File.Exists(Path.Combine(project, "keep.txt")) || Directory.Exists(projectRecord.Destination)) throw new Exception("Project uninstall escaped its skill folder.");
            using (var catalogs = new SkillCatalogService(Path.Combine(root, "cache"), new SkillFixtureTransport(SkillFixture())))
            using (var controller = new SkillLibraryController(catalogs, service, (_, _) => Task.FromResult(true)))
            {
                typeof(SkillLibraryController).GetProperty("Catalog", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(controller, catalog);
                var first = await service.InstallAsync(skill, target, "test", CancellationToken.None);
                var otherTarget = service.Target("opencode")!;
                var outcomes = await controller.InstallManyAsync(skill, [target, otherTarget]);
                if (outcomes.Length != 2 || !outcomes[0].Success || !outcomes[1].Success || controller.Installed.Length != 2) throw new Exception("Selected-target partial results were not verified independently.");
                foreach (var record in controller.Installed) await service.RemoveAsync(record, CancellationToken.None);
                var previousRequests = transport.Requests;
                outcomes = await controller.InstallManyAsync(skill, [target, otherTarget]);
                if (outcomes.Any(o => !o.Success) || transport.Requests - previousRequests != 1) throw new Exception("A multi-agent batch downloaded identical pinned content more than once.");
                foreach (var record in controller.Installed) await service.RemoveAsync(record, CancellationToken.None);
                var unmanaged = Path.Combine(target.Root, skill.Name); Directory.CreateDirectory(unmanaged);
                await File.WriteAllTextAsync(Path.Combine(unmanaged, "user.txt"), "preserve");
                outcomes = await controller.InstallManyAsync(skill, [target, otherTarget]);
                if (outcomes[0].Success || !outcomes[1].Success || !File.Exists(Path.Combine(unmanaged, "user.txt"))) throw new Exception("A destination conflict blocked an independent target or overwrote unmanaged files.");
                foreach (var record in controller.Installed) await service.RemoveAsync(record, default);
                Directory.Delete(unmanaged, true);
                var universalTargets = service.UniversalTargets(licensedSkill);
                previousRequests = transport.Requests;
                outcomes = await controller.InstallManyAsync(licensedSkill, universalTargets);
                if (outcomes.Any(o => !o.Success) || transport.Requests - previousRequests != 2 || controller.Installed.Length != universalTargets.Length) throw new Exception("Universal install duplicated downloads or omitted an uninstalled agent.");
                var modified = controller.Installed.Single(r => r.AgentId == "claude");
                await File.AppendAllTextAsync(Path.Combine(modified.Destination, "SKILL.md"), "local edits");
                await controller.RemoveManyAsync(controller.Installed);
                if (controller.Installed.Length != 1 || controller.Status != "Partial uninstall" || !Directory.Exists(modified.Destination)) throw new Exception("Universal uninstall did not preserve edits and process independent destinations.");
                await File.WriteAllBytesAsync(Path.Combine(modified.Destination, "SKILL.md"), bytes);
                await controller.RemoveManyAsync(controller.Installed);
                if (controller.Installed.Length != 0) throw new Exception("Universal uninstall left verified owned files.");
                Console.WriteLine("PASS selected-agent bulk installation continues after a conflict and records only verified successes");
            }
            if (service.Target("claude", @"\\wsl.localhost\Ubuntu\home") is not null || service.Target("claude", "//wsl.localhost/Ubuntu/home") is not null || service.Target("claude", "relative") is not null) throw new Exception("Unsafe project root accepted.");
            if (SkillInstallService.RevisionState(installed with { SkillId = catalog.Skills[0].Id, SourceIdentity = catalog.Skills[0].SourceIdentity, Revision = new string('0', 40) }, catalog) != "Revision changed — review required") throw new Exception("Revision differences were not reported honestly.");
            Console.WriteLine("PASS pinned byte-exact staging, independent inventory, ownership, existing-destination conflict, edited-file refusal, scoped removal and failed-install rollback");
            Console.WriteLine("PASS cancellation rollback, concurrent destination serialization, exclusive inventory lock refusal, unsupported agents and non-ordered revision-change detection");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private sealed class ContentTransport(byte[] bytes) : ISkillTransport
    {
        internal bool Corrupt; internal int Delay, Requests;
        public async Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        { Requests++; if (Delay > 0) await Task.Delay(Delay, ct); ct.ThrowIfCancellationRequested(); return new SkillResponse(Corrupt ? [0] : bytes); }
    }
    private sealed class SkillFixtureTransport(SkillBundle fixture) : ISkillTransport
    {
        internal SkillBundle CurrentFixture = fixture;
        internal int Resolutions, Requests; internal bool Fail; internal int Delay = 5;
        public async Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests); await Task.Delay(Delay, ct);
            if (Fail) throw new System.Net.Http.HttpRequestException("Offline fixture");
            if (uri.Host == "api.github.com")
            {
                Interlocked.Increment(ref Resolutions);
                return new(CurrentFixture.Channel == SkillCatalogChannel.Current
                    ? JsonSerializer.SerializeToUtf8Bytes(new { sha = CurrentFixture.Commit })
                    : JsonSerializer.SerializeToUtf8Bytes(new { @object = new { sha = CurrentFixture.Commit } }));
            }
            var path = string.Join('/', uri.AbsolutePath.Split('/').Skip(4));
            return new(path == "snapshot.json" ? CurrentFixture.Snapshot : CurrentFixture.Files[path]);
        }
    }
}
