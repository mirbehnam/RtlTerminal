using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.Skills;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static SkillEntry PackSample(SkillEntry original, string name, byte[] bytes, params string[] dependencyIds)
    {
        var node = JsonNode.Parse(original.Data.GetRawText())!;
        node["name"] = name; node["status"] = "active";
        node["source"]!["path"] = "skills/" + name;
        node["source"]!["licensePath"] = "skills/" + name + "/SKILL.md";
        node["source"]!["contentHash"] = SkillIntegrity.Hash(bytes);
        node["license"]!["path"] = "skills/" + name + "/SKILL.md";
        node["license"]!["url"] = original.Source.Text("repository") + "/blob/" + original.Revision + "/skills/" + name + "/SKILL.md";
        var file = new { path = "SKILL.md", type = "file", mode = "100644", size = bytes.Length, sha256 = SkillIntegrity.Hash(bytes), target = (string?)null };
        var manifest = SkillJson.Parse(JsonSerializer.SerializeToUtf8Bytes(new[] { file })).EnumerateArray().ToArray();
        node["source"]!["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root",
            entryPointHash = SkillIntegrity.Hash(bytes), contentId = SkillIntegrity.TreeHash(manifest), fileCount = 1, totalBytes = bytes.Length,
            symlinkCount = 0, submoduleCount = 0, manifest = new[] { file }, externalPathReferences = Array.Empty<string>() });
        node["dependencies"]!["required"] = JsonSerializer.SerializeToNode(dependencyIds.Select(id => new { id, name = id, versionConstraint = "" }));
        node["dependencies"]!["optional"] = new JsonArray();
        return new(JsonSerializer.SerializeToElement(node));
    }

    private sealed class PackDependenciesFake : SkillPackDependencies
    {
        internal readonly HashSet<string> Ready = [];
        internal readonly List<string> Calls = [];
        internal bool FailNode;
        internal TaskCompletionSource? Entered;
        internal TaskCompletionSource? Release;
        internal override Task<PackDependency> CheckAsync(PackDependency dependency, string? project, CancellationToken ct) =>
            Task.FromResult(dependency with { State = Ready.Contains(dependency.PackageIdentity) ? SkillRequirementState.Passed : SkillRequirementState.Missing, Detail = "" });
        internal override async Task<bool> InstallAsync(PackDependency dependency, string? project, RtlTerminal.TerminalCommandHost host,
            IProgress<ToolOperationProgress>? progress, CancellationToken ct)
        {
            Calls.Add(dependency.PackageIdentity); Entered?.TrySetResult();
            if (Release is not null) await Release.Task.WaitAsync(ct);
            if (FailNode && dependency.Id == "runtime/node") return false;
            Ready.Add(dependency.PackageIdentity); return true;
        }
    }

    private static async Task CheckSkillPacks(SkillCatalog original)
    {
        var root = Directory.CreateTempSubdirectory("rtl-pack-tests-").FullName;
        var bytes = Encoding.UTF8.GetBytes("---\nname: fixture\ndescription: pack test\n---\nfixture\n");
        var entries = new[] {
            PackSample(original.Skills[0], "pack-one", bytes),
            PackSample(original.Skills[1], "pack-two", bytes, "runtime/node", "system-tool/ffmpeg", "system-tool/ffprobe"),
            PackSample(original.Skills[2], "pack-three", bytes, "system-tool/ffmpeg") };
        var pack = JsonSerializer.SerializeToElement(new { id = "test-pack", name = "Test Pack", skills = entries.Select(e => e.Id).ToArray() });
        var catalog = new SkillCatalog(original.Bundle, original.Snapshot, entries, original.Categories, [pack], original.Sources);
        var transport = new ContentTransport(bytes);
        var store = new SkillInstallService(transport, Path.Combine(root, "data"), Path.Combine(root, "home"));
        using var cache = new SkillCatalogService(Path.Combine(root, "cache"), new SkillFixtureTransport(original.Bundle));
        using var controller = new SkillLibraryController(cache, store);
        typeof(SkillLibraryController).GetProperty("Catalog", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(controller, catalog);
        try
        {
            var preexisting = new List<SkillInstallRecord>();
            foreach (var target in store.UniversalTargets(entries[0]))
                preexisting.Add(await store.InstallAsync(entries[0], target, catalog.Version, default, verifiedContent: new(StringComparer.Ordinal)));
            var fake = new PackDependenciesFake();
            var preview = await controller.PreviewPackAsync("test-pack", null, default, fake);
            if (!preview.Skills[0].Installed || preview.Skills[1].Installed || fake.Calls.Count > 0) throw new Exception("Pack preview mutated installation or missed an installed skill.");
            if (preview.Dependencies.Count(d => d.Id == "system-tool/ffmpeg") != 1) throw new Exception("Duplicated a shared requirement.");
            var before = transport.Requests;
            var result = await controller.InstallPackAsync(preview, null, default, fake);
            if (result.Cancelled || result.Skills.Length != 3 || result.Skills.Any(r => !r.Success) || !result.Skills[0].AlreadyInstalled ||
                fake.Calls.Count(x => x == "ffmpeg-distribution") != 1 || fake.Calls[0] != "node-lts")
                throw new Exception("Batch sequencing, skip or shared-distribution installation failed.");
            if (transport.Requests - before != 2) throw new Exception("Pack downloaded a skill more than once for its universal targets.");
            var repeat = await controller.PreviewPackAsync("test-pack", null, default, fake);
            if (repeat.Skills.Any(s => !s.Installed) || repeat.Dependencies.Length == 0 ||
                repeat.Dependencies.Any(d => d.State != SkillRequirementState.Passed))
                throw new Exception("Installed pack or its retained runtime requirements were not recognized.");
            before = transport.Requests;
            var skipped = await controller.InstallPackAsync(repeat, null, default, fake);
            if (skipped.Skills.Any(s => !s.AlreadyInstalled) || transport.Requests != before) throw new Exception("Reinstall touched verified pack contents.");
            foreach (var record in preexisting) await store.VerifyAsync(record, default);

            var project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
            var inherited = await controller.PreviewPackAsync("test-pack", project, default, fake);
            if (!await controller.IsPackInstalledAsync(pack, project))
                throw new Exception("Pack list did not recognize verified Global installations.");
            if (inherited.Skills.Any(s => !s.Installed) || inherited.Dependencies.Any(d => d.State != SkillRequirementState.Passed))
                throw new Exception("Verified global installations or prepared tools did not satisfy project scope.");
            var inheritedResult = await controller.InstallPackAsync(inherited, null, default, fake);
            if (inheritedResult.Skills.Any(s => !s.AlreadyInstalled) || Directory.EnumerateFileSystemEntries(project).Any())
                throw new Exception("Inherited pack installation wrote into the project.");
            fake.Ready.Remove("ffmpeg-distribution");
            var toolsOnly = await controller.PreviewPackAsync("test-pack", project, default, fake);
            var toolsBefore = fake.Calls.Count;
            var downloadsBefore = transport.Requests;
            var repairedTools = await controller.InstallPackAsync(toolsOnly, null, default, fake);
            if (toolsOnly.Skills.Any(s => !s.Installed) || toolsOnly.Dependencies.All(d => d.State == SkillRequirementState.Passed) ||
                repairedTools.Skills.Any(s => !s.AlreadyInstalled) || repairedTools.ToolErrors?.Count != 0 ||
                fake.Calls.Count - toolsBefore != 1 || transport.Requests != downloadsBefore)
                throw new Exception("An installed pack could not prepare missing shared tools without redownloading skills.");
            fake.Ready.Remove(ToolRegistry.Find("node")!.Package.Id); fake.FailNode = true;
            var installedButMissingTool = await controller.PreviewPackAsync("test-pack", project, default, fake);
            var toolFailure = await controller.InstallPackAsync(installedButMissingTool, null, default, fake);
            if (toolFailure.ToolErrors?.Count != 1 || toolFailure.Skills.Any(s => !s.AlreadyInstalled) || controller.Status == "Pack installed")
                throw new Exception("An installed file inventory hid failed tool preparation.");
            fake.FailNode = false;
            var toolRecovery = await controller.InstallPackAsync(installedButMissingTool, null, default, fake);
            if (toolRecovery.ToolErrors?.Count != 0 || toolRecovery.Skills.Any(s => !s.AlreadyInstalled))
                throw new Exception("Tool-only retry did not retain installed skill copies.");
            foreach (var record in await store.ReadAsync(default))
                if (record.SkillId != entries[0].Id) await store.RemoveAsync(record, default);
            var projectPreview = await controller.PreviewPackAsync("test-pack", project, default, fake);
            await controller.ReadInstalledAsync();
            if (await controller.IsPackInstalledAsync(pack, project))
                throw new Exception("Partially installed pack could show an installed badge.");
            if (!projectPreview.Skills[0].Installed || projectPreview.Skills.Skip(1).Any(s => s.Installed) ||
                projectPreview.Skills.Skip(1).SelectMany(s => s.Targets).Any(t => t.Target.Scope != "Project"))
                throw new Exception("Mixed global and project pack preview used the wrong scope.");
            var blocked = Path.Combine(store.Target("claude", project)!.Root, entries[1].Name);
            Directory.CreateDirectory(blocked); await File.WriteAllTextAsync(Path.Combine(blocked, "user.txt"), "preserve");
            var partial = await controller.InstallPackAsync(projectPreview, null, default, fake);
            if (partial.Skills[1].Success || !partial.Skills[0].Success || !partial.Skills[2].Success ||
                await File.ReadAllTextAsync(Path.Combine(blocked, "user.txt")) != "preserve" || !partial.Skills[1].Targets.Any(t => t.Success))
                throw new Exception("One destination conflict interrupted independent skills or destroyed user content.");
            var recoveryPlan = await controller.PreviewPackAsync("test-pack", project, default, fake);
            if (!recoveryPlan.Skills[1].Targets.Any(t => t.PreserveExisting))
                throw new Exception("Manual installation was not disclosed as a backup during preview.");
            var recovered = await controller.InstallPackAsync(recoveryPlan, null, default, fake);
            if (recovered.Skills.Any(s => !s.Success)) throw new Exception("Previewed manual conflict did not recover generically.");
            var replacement = (await store.ReadAsync(default)).Single(r => r.SkillId == entries[1].Id && r.Scope == "Project" && r.AgentId == "claude");
            if (replacement.PreviousContentBackup is null ||
                await File.ReadAllTextAsync(Path.Combine(replacement.PreviousContentBackup, "user.txt")) != "preserve")
                throw new Exception("Manual skill content was lost instead of backed up.");
            await store.RemoveAsync(replacement, default);
            if (!File.Exists(Path.Combine(replacement.PreviousContentBackup, "user.txt")))
                throw new Exception("Managed uninstall removed the external backup.");
            var rollbackTarget = store.Target("claude", Directory.CreateDirectory(Path.Combine(root, "rollback")).FullName)!;
            var rollbackPath = Path.Combine(rollbackTarget.Root, entries[1].Name);
            Directory.CreateDirectory(rollbackPath); await File.WriteAllTextAsync(Path.Combine(rollbackPath, "user.txt"), "keep on failure");
            transport.Corrupt = true;
            try { await store.InstallAsync(entries[1], rollbackTarget, catalog.Version, default, preserveExisting: true); throw new Exception("Corrupt replacement accepted."); }
            catch (InvalidDataException) { }
            finally { transport.Corrupt = false; }
            if (await File.ReadAllTextAsync(Path.Combine(rollbackPath, "user.txt")) != "keep on failure")
                throw new Exception("Failed download changed the previous installation.");

            var failureProject = Directory.CreateDirectory(Path.Combine(root, "failure")).FullName;
            var failing = new PackDependenciesFake { FailNode = true };
            var failurePlan = await controller.PreviewPackAsync("test-pack", failureProject, default, failing);
            var failure = await controller.InstallPackAsync(failurePlan, null, default, failing);
            if (failure.Skills.Any(s => !s.Success) || failure.ToolErrors?.Count != 1)
                throw new Exception("Missing runtime must remain visible without blocking verified skill files.");
            var filesOnlyProject = Directory.CreateDirectory(Path.Combine(root, "files-only")).FullName;
            var filesOnly = await controller.PreviewPackAsync("test-pack", filesOnlyProject, default, failing, filesOnly: true);
            var beforeCalls = failing.Calls.Count;
            var files = await controller.InstallPackAsync(filesOnly, null, default, failing);
            if (files.Skills.Any(s => !s.Success) || failing.Calls.Count != beforeCalls)
                throw new Exception("Files-only deployment installed tools or was blocked by a missing runtime.");

            var cancelProject = Directory.CreateDirectory(Path.Combine(root, "cancel")).FullName;
            var paused = new PackDependenciesFake { Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            var cancelPlan = await controller.PreviewPackAsync("test-pack", cancelProject, default, paused);
            using var cancel = new CancellationTokenSource();
            var pending = controller.InstallPackAsync(cancelPlan, null, cancel.Token, paused);
            await paused.Entered.Task;
            try { await controller.InstallPackAsync(cancelPlan, null, default, paused); throw new Exception("Concurrent mutation accepted."); }
            catch (InvalidOperationException) { }
            cancel.Cancel(); var cancelled = await pending;
            if (!cancelled.Cancelled || controller.Mutating) throw new Exception("Cancelled pack retained its mutation lease.");
            var stale = cancelPlan with { CatalogId = "stale" };
            try { await controller.InstallPackAsync(stale, null, default, paused); throw new Exception("Stale pack preview accepted."); }
            catch (InvalidOperationException) { }
            var manualSkill = PackSample(original.Skills[0], "manual-runtimes", bytes,
                "system-tool/godot", "system-tool/blender", "system-tool/libreoffice");
            var manualPack = JsonSerializer.SerializeToElement(new { id = "manual-pack", name = "Manual runtimes", skills = new[] { manualSkill.Id } });
            using var manualController = new SkillLibraryController(cache, new SkillInstallService(transport,
                Path.Combine(root, "manual-data"), Path.Combine(root, "manual-home")));
            typeof(SkillLibraryController).GetProperty("Catalog", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(manualController,
                new SkillCatalog(original.Bundle, original.Snapshot, [manualSkill], original.Categories, [manualPack], original.Sources));
            var manualDependencies = new PackDependenciesFake();
            var manualPlan = await manualController.PreviewPackAsync("manual-pack", null, default, manualDependencies);
            var manualResult = await manualController.InstallPackAsync(manualPlan, null, default, manualDependencies);
            if (manualResult.Skills.Any(s => !s.Success) || manualDependencies.Calls.Count != 0 || manualResult.ToolErrors?.Count != 3 ||
                manualPlan.Dependencies.Any(d => SkillPackDependencies.CanInstall(d, null)))
                throw new Exception("Full application requirements blocked skill files or initiated installation.");
            Console.WriteLine("PASS missing Godot/Blender/LibreOffice: verified skill files install, three unmet runtimes remain visible, no application install calls");
            Console.WriteLine("PASS pack preview, existing/older installations, one download per skill, shared tools, prerequisite order, scope isolation, partial failure, cancellation and mutation exclusion");
        }
        finally { Directory.Delete(root, true); }
    }
}
