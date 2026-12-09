using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static SkillBundle SkillFixture() => JsonSerializer.Deserialize<SkillBundle>(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "native-bundle.json")), SkillJson.Options)!;
    private static async Task CheckSkillLibrary()
    {
        var fixture = SkillFixture(); var catalog = SkillIntegrity.Validate(fixture);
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
            node["source"]!["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root", entryPointHash = SkillIntegrity.Hash(bytes), contentId = SkillIntegrity.TreeHash(manifest), fileCount = 1, totalBytes = bytes.Length, symlinkCount = 0, submoduleCount = 0, manifest = new[] { entry }, externalPathReferences = System.Array.Empty<string>() });
            var skill = new SkillEntry(SkillJson.Parse(Encoding.UTF8.GetBytes(node.ToJsonString())));
            var transport = new ContentTransport(bytes);
            var service = new SkillInstallService(transport, Path.Combine(root, "data"), Path.Combine(root, "home"));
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
            Console.WriteLine("PASS pinned byte-exact staging, independent inventory, ownership, existing-destination conflict, edited-file refusal, scoped removal and failed-install rollback");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private sealed class ContentTransport(byte[] bytes) : ISkillTransport
    {
        internal bool Corrupt;
        public Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        { ct.ThrowIfCancellationRequested(); return Task.FromResult(new SkillResponse(Corrupt ? [0] : bytes)); }
    }
    private sealed class SkillFixtureTransport(SkillBundle fixture) : ISkillTransport
    {
        internal int Resolutions, Requests; internal bool Fail;
        public async Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests); await Task.Delay(5, ct);
            if (Fail) throw new System.Net.Http.HttpRequestException("Offline fixture");
            if (uri.Host == "api.github.com") { Interlocked.Increment(ref Resolutions); return new(JsonSerializer.SerializeToUtf8Bytes(new { sha = fixture.Commit })); }
            var path = string.Join('/', uri.AbsolutePath.Split('/').Skip(4));
            return new(path == "snapshot.json" ? fixture.Snapshot : fixture.Files[path]);
        }
    }
}
