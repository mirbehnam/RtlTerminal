using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.Skills;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static SkillBundle CurrentSkillFixture()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "catalog-060.json.gz"));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<SkillBundle>(zip, SkillJson.Options)!;
    }
    private static SkillBundle ProfileFixture()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "profiles-bundle.json.gz"));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<SkillBundle>(zip, SkillJson.Options)!;
    }

    private static void CheckLocalProfiles(SkillCatalog legacy)
    {
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "catalog-060.json.gz")))
        using (var zip = new GZipStream(file, CompressionMode.Decompress))
        {
            var current = SkillIntegrity.Validate(JsonSerializer.Deserialize<SkillBundle>(zip, SkillJson.Options)!);
            if (current.Version != "0.6.0" || current.Skills.Length != 96 || current.Packs.Length != 19 || current.Skills.Count(s => s.Status == "active") != 91)
                throw new Exception("Current catalog baseline failed.");
            foreach (var pack in current.Packs)
                if (SkillPackIcons.Create(pack.Text("icon")).Data is null) throw new Exception("Missing native pack artwork fallback.");
            foreach (var skill in current.Skills.Where(s => s.LocalProfile!.Reviewed))
                foreach (var id in skill.LocalProfile!.Tools.Keys)
                    if (ToolRegistry.ForDependency(id) is null && ToolRegistry.Manual(id) is null) throw new Exception("Unmapped current dependency: " + id);
            Console.WriteLine("PASS immutable catalog 0.6.0, 96 entries, 19 dynamic packs, current dependency IDs and native artwork");
        }
        var fixture = ProfileFixture();
        var catalog = SkillIntegrity.Validate(fixture);
        if (legacy.Version != "0.3.1" || legacy.Skills.Any(x => x.LocalProfile != null) ||
            catalog.Version != "0.5.0" || catalog.Skills.Length != 26 ||
            catalog.Skills.Count(x => x.LocalProfile is { Reviewed: true, Pricing: "free" }) != 14 ||
            catalog.Skills.Count(x => x.LocalProfile is { Reviewed: true, Pricing: "hybrid" }) != 7 ||
            catalog.Skills.Any(x => x.LocalProfile!.CanExecuteLocally))
            throw new Exception("Profile admission or isolation boundary regression.");

        void Reject(Action<JsonNode> edit)
        {
            var changed = RewriteSkillFile(fixture, "catalog.json", root => edit(root["skills"]![0]!));
            try { SkillIntegrity.Validate(changed); throw new Exception("Unsafe profile accepted."); }
            catch (InvalidDataException) { }
        }
        Reject(x => x.AsObject().Remove("localMode"));
        Reject(x => x["localMode"]!["evidence"]!["commit"] = new string('a', 40));
        Reject(x => x["localMode"]!["evidence"]!["contentId"] = "sha256:" + new string('a', 64));
        Reject(x => x["localMode"]!["reviewedTools"] = new JsonArray());
        foreach (var flag in new[] { "paidFallback", "requiresAccount", "requiresApiKey", "automaticTransmission" })
        {
            Reject(x => x["localMode"]![flag] = true);
            Reject(x => x["localMode"]![flag] = null);
        }
        Reject(x => x["localMode"]!["executionRestrictions"]!["credentials"] = "inherit");
        Reject(x => x["localMode"]!["executionRestrictions"]!["telemetry"] = true);
        Reject(x => x["localMode"]!["executionRestrictions"]!["network"] = "unrestricted");
        Reject(x => x["localMode"]!["executionRestrictions"]!["executeMetadata"] = true);
        var future = RewriteSkillFile(fixture, "catalog.json", root =>
        {
            root["catalogVersion"] = "0.6.1";
            root["skills"]![0]!["localMode"]!["pricing"] = "unknown";
        });
        var snapshot = JsonNode.Parse(future.Snapshot)!;
        snapshot["catalogVersion"] = "0.6.1";
        snapshot["snapshotVersion"] = "0.6.1";
        var next = SkillIntegrity.Validate(future with { Snapshot = JsonSerializer.SerializeToUtf8Bytes(snapshot) });
        if (next.Version != "0.6.1" || next.Skills[0].LocalProfile!.Reviewed) throw new Exception("Unknown pricing was trusted.");
        Console.WriteLine("PASS 0.3.1 / 0.5.0 / future local profiles, pinned evidence, denied risky execution policies.");
    }

    private static async Task CheckProfilePlans()
    {
        var catalog = SkillIntegrity.Validate(ProfileFixture());
        foreach (var entry in catalog.Skills.Where(x => x.LocalProfile!.Reviewed))
        {
            var deps = SkillLocalProfile.Requirements(entry);
            if (!deps.Array("required").Select(t => t.Text("id")).ToHashSet().SetEquals(entry.LocalProfile!.Tools.Keys)
                || deps.Array("optional").Length != 0 ||
                entry.LocalProfile.Tools.Keys.Any(id => ToolRegistry.ForDependency(id) is null && ToolRegistry.Manual(id) is null))
                throw new Exception("Unmapped or out-of-profile dependency.");
        }
        var skill = catalog.Skills.Single(x => x.Name == "hyperframes");
        var dir = Directory.CreateTempSubdirectory("rtl-cli-").FullName;
        try
        {
            var good = catalog.Bundle;
            using (var publisher = new SkillCatalogService(dir, new SkillFixtureTransport(good)))
                await publisher.RefreshAsync(default);
            var changed = RewriteSkillFile(good, "catalog.json",
                root => root["skills"]![0]!["localMode"]!["paidFallback"] = true) with { Commit = new string('b', 40) };
            using (var invalid = new SkillCatalogService(dir, new SkillFixtureTransport(changed)))
            {
                try { await invalid.RefreshAsync(default); throw new Exception("Invalid profile was published."); }
                catch (InvalidDataException) { }
            }
            using (var recovered = new SkillCatalogService(dir, new SkillFixtureTransport(good) { Fail = true }))
                if ((await recovered.CachedAsync(default))?.ContentId != catalog.ContentId)
                    throw new Exception("Invalid update displaced the last verified profile snapshot.");

            var nodeRoot = Directory.CreateDirectory(Path.Combine(dir, "runtime")).FullName;
            await File.WriteAllTextAsync(Path.Combine(nodeRoot, "winget.exe"), "fixture");
            var nodeProbe = new RtlTerminal.AI.DoctorToolProbe((_, _, _, _) => Task.FromResult((0, "1.0.0", false)), () => nodeRoot, () => nodeRoot, false);
            var runtimeService = new ToolInstallationService(new ToolDetectionService(nodeProbe, Path.Combine(dir, "node-cache"), () => nodeRoot));
            var runtime = await runtimeService.PlanAsync(ToolRegistry.ForDependency("runtime/node")!, "Windows", dir, default);
            if (!runtime.Command!.Arguments.Contains("OpenJS.NodeJS.LTS") || runtime.Command.Arguments.Contains("--force") ||
                !runtime.Tool.Package.Components.SequenceEqual(new[] { "node", "npm" }))
                throw new Exception("Unsafe Node.js prerequisite plan.");
            foreach (var name in new[] { "node.exe", "npm.cmd", "winget.exe" })
                await File.WriteAllTextAsync(Path.Combine(dir, name), "fixture");
            var probe = new RtlTerminal.AI.DoctorToolProbe((file, _, _, _) =>
            {
                if (file.Contains("hyperframes")) throw new Exception("Profile CLI executed.");
                return Task.FromResult((0, "22.19.0", false));
            }, () => dir, () => dir, false);
            var detector = new ToolDetectionService(probe, Path.Combine(dir, "cache"), () => dir);
            var checker = new SkillRequirementService(testProbe: (id, run, minimum, ct) =>
                detector.ProbeAsync(id, "Windows", run, minimum, ct));
            var service = new ToolInstallationService(detector, Path.Combine(dir, "tools"));
            var installer = new SkillDependencyInstaller(checker, service);
            var plan = await installer.PrepareAsync(skill, null, ["cli/hyperframes", "system-tool/ffmpeg", "system-tool/ffprobe"], default);
            var cli = plan.Installations.Single(x => x.Tool.Id == "hyperframes");
            if (plan.Installations.Length != 2 || !cli.Command!.Arguments.Contains("hyperframes@0.10.26") ||
                !cli.Command.Arguments.Contains("--ignore-scripts") || ReviewedCli.Match("hyperframes", skill.Revision, "0.10.36") != null ||
                ReviewedCli.Match("hyperframes", "18d67e145a3e8f28a039adb074d2030055fda88a", "0.10.36") is null)
                throw new Exception("CLI pin or shared FFmpeg plan regression.");
            var result = await service.InstallAsync(cli, async (command, ct) =>
            {
                var module = Path.Combine(dir, "node_modules", "hyperframes");
                Directory.CreateDirectory(Path.Combine(module, "bin"));
                await File.WriteAllTextAsync(Path.Combine(dir, "hyperframes.cmd"), "fixture", ct);
                await File.WriteAllTextAsync(Path.Combine(module, "bin", "hyperframes.mjs"), "fixture", ct);
                await File.WriteAllTextAsync(Path.Combine(module, "package.json"),
                    """{"name":"hyperframes","version":"0.10.26","bin":{"hyperframes":"bin/hyperframes.mjs"}}""", ct);
                return new RtlTerminal.CommandResult(0, false);
            }, null, default);
            if (!result.Verified || (await checker.CheckAsync(skill, null, default)).Single(r => r.Id == "cli/hyperframes").State != SkillRequirementState.Passed)
                throw new Exception("Reviewed CLI installation was not verified.");
            if (SkillRequirementService.CheckVersion("0.10.36", "=0.10.26") == SkillRequirementState.Passed)
                throw new Exception("A newer release bypassed a revision pin.");
            Console.WriteLine("PASS all local dependency sets, shared distribution, exact CLI plan and passive package verification (controlled terminal).");
        }
        finally { Directory.Delete(dir, true); }
    }
}
