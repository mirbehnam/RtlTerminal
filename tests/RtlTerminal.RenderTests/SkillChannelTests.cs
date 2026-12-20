using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static SkillBundle ChannelFixture()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "catalog-v2-080.json.gz"));
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<SkillBundle>(gzip, SkillJson.Options)!;
    }
    private static void RejectChannel(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new Exception("Invalid channel or inventory was accepted.");
    }
    private static async Task CheckSkillChannels()
    {
        var current = ChannelFixture();
        var catalog = SkillIntegrity.Validate(current, SkillCatalogChannel.Current);
        var legacy = ExpandedSkillFixture();
        if (SkillIntegrity.Validate(legacy).Version != "0.7.0" || catalog.Version != "0.8.0") throw new Exception("Channel baselines changed.");
        var cpp = catalog.Skills.Single(SkillIntegrity.IsCppSkill);
        if (cpp.Integrity.Array("manifest").Length != 3870 || cpp.Integrity.GetProperty("totalBytes").GetInt64() != 46_387_316 ||
            SkillInstallService.BlockReason(cpp) is { } || cpp.LocalProfile?.CanExecuteLocally != false ||
            cpp.LocalProfile.Exclusions.All(x => !x.Contains("review", StringComparison.OrdinalIgnoreCase))) throw new Exception("C++ source or local-mode disclosure rejected.");
        SkillIntegrity.Manifest(cpp, true);
        var recommended = catalog.Packs.OrderBy(p => p.GetProperty("order").GetInt32()).First();
        if (recommended.Text("id") != "cpp-video-animation-production" || !recommended.GetProperty("featured").GetBoolean() ||
            !catalog.Packs.Any(p => p.Text("id").Contains("godot", StringComparison.OrdinalIgnoreCase))) throw new Exception("Recommended C++ pack or separate Godot packs missing.");
        RejectChannel(() => SkillIntegrity.Validate(current));
        RejectChannel(() => SkillIntegrity.Validate(current with { Channel = "main" }));
        RejectChannel(() => SkillIntegrity.Validate(legacy with { Channel = "catalog-v2" }, "catalog-v2"));
        var wrongLocator = JsonNode.Parse(Encoding.UTF8.GetString(current.Snapshot))!;
        wrongLocator["base"]!["repository"] = "https://github.com/other/catalog";
        RejectChannel(() => SkillIntegrity.Validate(current with { Snapshot = JsonSerializer.SerializeToUtf8Bytes(wrongLocator) }, "catalog-v2"));
        var corrupt = current with { Files = new(current.Files) }; corrupt.Files["catalog.json"] = [0];
        RejectChannel(() => SkillIntegrity.Validate(corrupt, "catalog-v2"));
        var root = Path.Combine(Path.GetTempPath(), "rtl-skill-channels-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using (var old = new SkillCatalogService(root, new SkillFixtureTransport(legacy)))
                await old.RefreshAsync(default);
            var transport = new ChannelTransport(current);
            using (var service = new SkillCatalogService(root, transport, "catalog-v2"))
            {
                if (await service.CachedAsync(default) is not null) throw new Exception("New feed read legacy cache.");
                await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => service.RefreshAsync(default)));
                if (transport.Resolves != 1 || transport.Downloads != current.Files.Count + 1 || transport.ForeignValidators) throw new Exception("Resolution, pinned downloads or cache validator isolation failed.");
                var downloads = transport.Downloads;
                await service.RefreshAsync(default);
                if (transport.Downloads != downloads) throw new Exception("Unchanged commit redownloaded files.");
                transport.BrokenSnapshot = true;
                try { await service.RefreshAsync(default); throw new Exception("Bad refresh accepted."); }
                catch (Exception ex) when (ex is InvalidDataException or JsonException) { }
                if (service.Memory?.ContentId != catalog.ContentId) throw new Exception("Last-known-good memory was lost.");
            }
            using (var offline = new SkillCatalogService(root, new SkillFixtureTransport(legacy) { Fail = true }))
                if ((await offline.CachedAsync(default))?.Version != "0.7.0") throw new Exception("Legacy cache was modified.");
            using (var offline = new SkillCatalogService(root, new ChannelTransport(current) { Fail = true }, "catalog-v2"))
                if ((await offline.CachedAsync(default))?.Version != "0.8.0") throw new Exception("New cache was lost.");
            var mainCache = Path.Combine(root, "catalog-cache.json");
            var newCache = Path.Combine(root, "channels", "catalog-v2", "catalog-cache.json");
            await File.WriteAllBytesAsync(newCache, await File.ReadAllBytesAsync(mainCache));
            File.Delete(Path.Combine(root, "channels", "catalog-v2", "catalog-cache.backup.json"));
            using (var wrongCache = new SkillCatalogService(root, new ChannelTransport(current) { Fail = true }, "catalog-v2"))
                if (await wrongCache.CachedAsync(default) is not null) throw new Exception("A copied foreign cache was accepted.");
            await CheckLargeSkillInstallation(cpp, root);
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("PASS frozen 0.7.0 / catalog-v2 0.8.0, immutable single-flight resolution, channel/ETag/cache isolation, offline LKG, 3870-entry source and local-mode disclosures");
    }
    private sealed class ChannelTransport(SkillBundle bundle) : ISkillTransport
    {
        internal int Resolves, Downloads; internal bool ForeignValidators, BrokenSnapshot, Fail;
        public Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Fail) throw new System.Net.Http.HttpRequestException("Offline");
            if (uri == SkillCatalogChannel.Resolver("catalog-v2"))
            {
                if (Interlocked.Increment(ref Resolves) == 1 && (etag is not null || modified is not null)) ForeignValidators = true;
                return Task.FromResult(new SkillResponse(Encoding.UTF8.GetBytes(BrokenSnapshot ? new string('c', 40) : bundle.Commit), "v2-etag"));
            }
            var expectedCommit = BrokenSnapshot ? new string('c', 40) : bundle.Commit;
            if (!uri.AbsoluteUri.StartsWith(SkillCatalogService.Raw(expectedCommit, "").AbsoluteUri, StringComparison.Ordinal) || etag is not null || modified is not null)
                throw new Exception("Unpinned download or foreign content validators.");
            Interlocked.Increment(ref Downloads);
            var path = string.Join('/', uri.AbsolutePath.Split('/').Skip(4));
            var bytes = path == "snapshot.json" ? BrokenSnapshot ? new byte[] { 0 } : bundle.Snapshot : bundle.Files[path];
            if (bytes.Length > maximumBytes) throw new InvalidDataException("Transport bound.");
            return Task.FromResult(new SkillResponse(bytes));
        }
    }
    private static async Task CheckLargeSkillInstallation(SkillEntry template, string root)
    {
        // Controlled bytes and paths, not a claim of rendering the upstream recipes.
        var contents = new Dictionary<string, byte[]> { ["SKILL.md"] = new byte[2_228_224] };
        var common = new byte[11_000];
        for (var i = 1; i < 3870; i++) contents[$"files/{i:D4}.bin"] = common;
        var total = contents.Values.Sum(x => (long)x.Length);
        contents["files/3869.bin"] = new byte[checked((int)(11_000 + 46_387_316 - total))];
        var entries = contents.Select(p => JsonSerializer.SerializeToElement(new { path = p.Key, type = "file", mode = "100644", size = p.Value.Length, sha256 = SkillIntegrity.Hash(p.Value), target = (string?)null })).ToArray();
        var node = JsonNode.Parse(template.Data.GetRawText())!;
        node["source"]!["contentHash"] = SkillIntegrity.Hash(contents["SKILL.md"]);
        node["source"]!["integrity"] = JsonSerializer.SerializeToNode(new { algorithm = "sha256-tree-v1", scope = "skill-root", entryPointHash = SkillIntegrity.Hash(contents["SKILL.md"]), contentId = SkillIntegrity.TreeHash(entries), fileCount = entries.Length, totalBytes = 46_387_316, symlinkCount = 0, submoduleCount = 0, manifest = entries });
        node["license"]!["path"] = template.Source.Text("path") + "/SKILL.md";
        var skill = new SkillEntry(JsonSerializer.SerializeToElement(node));
        if (SkillInstallService.BlockReason(skill) is { } reason) throw new Exception(reason);
        var boundary = node.DeepClone();
        var boundaryManifest = boundary["source"]!["integrity"]!["manifest"]!.AsArray();
        for (var i = 3870; i < 4000; i++)
            boundaryManifest.Add(JsonSerializer.SerializeToNode(new { path = $"empty/{i}.txt", type = "file", mode = "100644", size = 0, sha256 = SkillIntegrity.Hash([]), target = (string?)null }));
        boundary["source"]!["integrity"]!["fileCount"] = 4000;
        boundary["source"]!["integrity"]!["contentId"] = SkillIntegrity.TreeHash(JsonSerializer.SerializeToElement(boundaryManifest).EnumerateArray());
        SkillIntegrity.Manifest(new(JsonSerializer.SerializeToElement(boundary)), false);
        boundaryManifest.Add(JsonSerializer.SerializeToNode(new { path = "empty/overflow.txt", type = "file", mode = "100644", size = 0, sha256 = SkillIntegrity.Hash([]), target = (string?)null }));
        boundary["source"]!["integrity"]!["fileCount"] = 4001;
        RejectChannel(() => SkillIntegrity.Manifest(new(JsonSerializer.SerializeToElement(boundary)), false));
        void Mutate(Action<JsonNode> mutate, bool windows = true)
        {
            var broken = node.DeepClone(); mutate(broken);
            RejectChannel(() => SkillIntegrity.Manifest(new(JsonSerializer.SerializeToElement(broken)), windows));
        }
        Mutate(n => n["source"]!["integrity"]!["fileCount"] = 4001, false);
        Mutate(n => n["source"]!["integrity"]!["manifest"]![0]!["size"] = 3_000_001, false);
        Mutate(n => { foreach (var f in n["source"]!["integrity"]!["manifest"]!.AsArray()) f!["size"] = 20_000; n["source"]!["integrity"]!["totalBytes"] = 77_400_000; }, false);
        Mutate(n => n["source"]!["integrity"]!["manifest"]![0]!["path"] = "../outside");
        Mutate(n => n["source"]!["integrity"]!["manifest"]![0]!["sha256"] = "sha256:" + new string('0', 64));
        using var cancel = new CancellationTokenSource();
        var transport = new LargeContentTransport(contents);
        var data = Path.Combine(root, "inventory"); var home = Path.Combine(root, "home");
        var service = new SkillInstallService(transport, data, home); var target = service.Target("shared")!;
        var progress = new PathProgress();
        var record = await service.InstallAsync(skill, target, "test", default, progress);
        if (progress.Count != 3870 || progress.Verifications == 0 || transport.Requests != 3870) throw new Exception("Large download/progress incomplete.");
        var reopened = new SkillInstallService(transport, data, home);
        var persisted = (await reopened.ReadAsync(default)).Single();
        await reopened.VerifyAsync(persisted, default); await reopened.RemoveAsync(persisted, default);
        transport.Requests = 0; transport.Cancel = cancel;
        try { await service.InstallAsync(skill, target, "test", cancel.Token); throw new Exception("Large install ignored cancellation."); }
        catch (OperationCanceledException) { }
        if (Directory.Exists(record.Destination) || (await service.ReadAsync(default)).Length != 0) throw new Exception("Cancelled large install retained ownership or files.");
        transport.Cancel = null; transport.Tamper = true;
        try { await service.InstallAsync(skill, target, "test", default); throw new Exception("Tampered download installed."); } catch (InvalidDataException) { }
        if ((await service.ReadAsync(default)).Length != 0) throw new Exception("Tampered installation persisted.");
        var oversizedNotice = new byte[3_000_001];
        var externalLicense = node.DeepClone();
        externalLicense["license"]!["path"] = "LICENSE";
        externalLicense["license"]!["evidenceHash"] = SkillIntegrity.Hash(oversizedNotice);
        var licenseService = new SkillInstallService(new ContentTransport(oversizedNotice), data, home);
        try { await licenseService.InstallAsync(new(JsonSerializer.SerializeToElement(externalLicense)), target, "test", default); throw new Exception("Oversized external license installed."); }
        catch (InvalidDataException) { }
        if ((await licenseService.ReadAsync(default)).Length != 0) throw new Exception("Oversized license persisted.");
        Console.WriteLine("PASS controlled 3870-file / 46,387,316-byte download, progress, disk verification, inventory reload/remove, cancellation rollback, count/byte overflow, unsafe paths and tampering");
    }
    private sealed class PathProgress : IProgress<string>
    {
        internal int Count, Verifications;
        public void Report(string value)
        {
            if (value.Contains(" / 3870", StringComparison.Ordinal)) Verifications++;
            else Count++;
        }
    }
    private sealed class LargeContentTransport(Dictionary<string, byte[]> contents) : ISkillTransport
    {
        internal int Requests; internal CancellationTokenSource? Cancel; internal bool Tamper;
        public Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            if (++Requests == 100) Cancel?.Cancel();
            ct.ThrowIfCancellationRequested();
            var path = string.Join('/', uri.AbsolutePath.Split('/').Skip(6));
            var bytes = contents[path];
            if (maximumBytes != 3_000_000 || bytes.Length > maximumBytes) throw new Exception("Per-skill transport bound not applied.");
            return Task.FromResult(new SkillResponse(Tamper ? [1] : bytes));
        }
    }
}
