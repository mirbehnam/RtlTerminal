using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static SkillBundle ExpandedSkillFixture()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "catalog-070.json.gz"));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<SkillBundle>(zip, SkillJson.Options)!;
    }
    private static SkillStatsBundle RepositoryStatsFixture()
    {
        var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "repository-stats.json"));
        using var resource = typeof(SkillEntry).Assembly.GetManifestResourceStream("RtlTerminal.Features.Skills.Schemas.repository-stats.schema.json")!;
        using var bytes = new MemoryStream(); resource.CopyTo(bytes);
        var schema = bytes.ToArray();
        var hashes = Encoding.UTF8.GetBytes(SkillIntegrity.Hash(data)[7..] + "  repository-stats.json\n" +
            SkillIntegrity.Hash(schema)[7..] + "  schemas/repository-stats.schema.json\n");
        return new(data, schema, hashes, new string('b', 40), DateTimeOffset.UtcNow);
    }
    private static async Task CheckRepositoryStatistics()
    {
        var fixture = RepositoryStatsFixture(); var stats = SkillRepositoryStats.Validate(fixture);
        var catalog = SkillIntegrity.Validate(ExpandedSkillFixture());
        if (catalog.Version != "0.7.0" || catalog.Skills.Length != 153 || catalog.Packs.Length != 22)
            throw new Exception("Expanded catalog baseline failed.");
        var single = stats.ForPack(catalog.Packs.Single(p => p.Text("id") == "ui-ux-pro-max"), catalog);
        if (single.Length != 1 || single[0].FullName.ToLowerInvariant() != "nextlevelbuilder/ui-ux-pro-max-skill" || single[0].Stars is null)
            throw new Exception("Independent pack repository did not retain its own counts.");
        if (stats.ForPack(catalog.Packs.Single(p => p.Text("id") == "full-stack-developer"), catalog).Length < 2)
            throw new Exception("Multi-repository pack sources were merged.");
        if (stats.Find("https://github.com/ANTHROPICS/skills.git/")?.RepositoryId != stats.Find("https://github.com/anthropics/skills")?.RepositoryId ||
            stats.Find("https://evil.example/anthropics/skills") is not null)
            throw new Exception("Repository normalization failure.");
        SkillStatsBundle Edit(Action<JsonNode> edit)
        {
            var json = JsonNode.Parse(fixture.Data)!; edit(json);
            return fixture with { Data = JsonSerializer.SerializeToUtf8Bytes(json), Seed = true, Checksums = null };
        }
        void Reject(Action<JsonNode> edit)
        {
            try { SkillRepositoryStats.Validate(Edit(edit)); throw new Exception("Invalid statistics admitted."); }
            catch (InvalidDataException) { }
        }
        Reject(j => j["schemaVersion"] = 2);
        Reject(j => j["repositories"]![0]!["stars"] = -1);
        Reject(j => j["repositories"]![0]!["stars"] = 1.25);
        Reject(j => j["repositories"]![0]!["stars"] = null);
        Reject(j => j["repositories"]![0]!["freshness"] = "unknown");
        Reject(j => j["repositories"]![1]!["repositoryId"] = j["repositories"]![0]!["repositoryId"]!.DeepClone());
        Reject(j => j["repositories"]![1]!["aliases"] = new JsonArray(j["repositories"]![0]!["fullName"]!.GetValue<string>().ToLowerInvariant()));
        Reject(j => j["repositories"]![0]!["repositoryUrl"] = "https://github.com/other/repo");
        var zero = SkillRepositoryStats.Validate(Edit(j => { j["repositories"]![0]!["stars"] = 0; j["repositories"]![0]!["forks"] = 0; }));
        if (zero.Repositories[0].Stars != 0 || !SkillStatisticsText.Counts(zero.Repositories[0]).Contains("★ 0")) throw new Exception("Known zero treated as unknown.");
        var unknown = SkillRepositoryStats.Validate(Edit(j =>
        {
            var row = j["repositories"]![0]!;
            foreach (var key in new[] { "repositoryId", "stars", "forks", "repositoryUpdatedAt", "repositoryPushedAt", "fetchedAt" }) row[key] = null;
            row["status"] = "unavailable"; row["freshness"] = "unknown";
        }));
        var unknownOrder = SkillOrdering.Apply(catalog.Skills, SkillSort.MostStars, unknown).ToArray();
        var unknownIndex = Array.FindIndex(unknownOrder, s => unknown.Find(s)?.Stars is null);
        if (unknownIndex < 0 || unknownOrder.Skip(unknownIndex).Any(s => unknown.Find(s)?.Stars is not null))
            throw new Exception("Unknown counts were not placed after known counts.");
        var renamed = SkillRepositoryStats.Validate(Edit(j => j["repositories"]![0]!["aliases"] = new JsonArray("prior/name")));
        if (renamed.Find("https://github.com/prior/name")?.RepositoryId != renamed.Repositories[0].RepositoryId) throw new Exception("Repository rename alias failed.");
        if (!(stats.Repositories[0] with { FetchedAt = DateTimeOffset.UtcNow.AddHours(-97) }).IsStale(DateTimeOffset.UtcNow)) throw new Exception("Old observation shown fresh.");
        try { SkillRepositoryStats.Validate(fixture with { Data = [1, 2, 3] }); throw new Exception("Corrupt data accepted."); } catch (InvalidDataException) { }
        var stars = SkillOrdering.Apply(catalog.Skills, SkillSort.MostStars, stats).ToArray();
        var known = stars.Where(s => stats.Find(s)?.Stars is not null).ToArray();
        if (!known.Select(s => stats.Find(s)!.Stars).SequenceEqual(known.Select(s => stats.Find(s)!.Stars).OrderDescending()) ||
            stars.Take(known.Length).Any(s => stats.Find(s)?.Stars is null)) throw new Exception("Stars not sorted numerically with unknown last.");
        var forks = SkillOrdering.Apply(catalog.Skills, SkillSort.MostForked, stats).Where(s => stats.Find(s)?.Forks is not null).Select(s => stats.Find(s)!.Forks).ToArray();
        if (!forks.SequenceEqual(forks.OrderDescending())) throw new Exception("Fork sorting failed.");
        var az = SkillOrdering.Apply(catalog.Skills.Reverse(), SkillSort.NameAscending, stats).ToArray();
        if (!az.SequenceEqual(catalog.Skills.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id, StringComparer.Ordinal))) throw new Exception("Deterministic name sort failed.");
        foreach (var sort in new[] { SkillSort.RecentlyAdded, SkillSort.CatalogUpdated })
        {
            var ordered = SkillOrdering.Apply(catalog.Skills, sort, stats).ToArray();
            var key = sort == SkillSort.RecentlyAdded ? "addedAt" : "updatedAt";
            if (!ordered.Select(s => s.Data.Text(key)).SequenceEqual(ordered.Select(s => s.Data.Text(key)).OrderDescending(StringComparer.Ordinal))) throw new Exception("Catalog date sort failed.");
        }
        var root = Path.Combine(Path.GetTempPath(), "rtl-stats-" + Guid.NewGuid().ToString("N"));
        try
        {
            var transport = new StatsTransport(fixture);
            using (var service = new SkillRepositoryStatsService(root, transport))
            {
                using var stop = new CancellationTokenSource();
                var cancelled = service.RefreshAsync(catalog.Bundle.Commit, true, stop.Token);
                var shared = service.RefreshAsync(catalog.Bundle.Commit, true, default); stop.Cancel();
                try { await cancelled; throw new Exception("Consumer cancellation ignored."); } catch (OperationCanceledException) { }
                var first = await shared;
                if (first is null || transport.Calls != 6) throw new Exception("Statistics single-flight, immutable distribution or catalog supplement failed.");
                await service.RefreshAsync(catalog.Bundle.Commit, false, default);
                if (transport.Calls != 6) throw new Exception("Fresh statistics were downloaded again.");
                await service.RefreshAsync(catalog.Bundle.Commit, true, default);
                if (transport.Calls != 7) throw new Exception("Same commit did not reuse verified bytes.");
                transport.Commit = new string('c', 40); transport.Corrupt = true;
                if (await service.RefreshAsync(catalog.Bundle.Commit, true, default) is null || service.Error is null) throw new Exception("Invalid feed replaced last good stats.");
                transport.Offline = true;
                if (await service.RefreshAsync(catalog.Bundle.Commit, true, default) is null) throw new Exception("Offline statistics lost.");
            }
            File.WriteAllText(Path.Combine(root, "repository-stats-cache.json"), "{");
            using (var recovered = new SkillRepositoryStatsService(root, transport))
                if (await recovered.CachedAsync(default) is null) throw new Exception("Statistics backup recovery failed.");
            using (var seed = new SkillRepositoryStatsService(Path.Combine(root, "seed"), new StatsTransport(fixture) { FailFeed = true }))
                if ((await seed.RefreshAsync(catalog.Bundle.Commit, true, default))?.Bundle.Seed != true) throw new Exception("Pinned catalog seed fallback failed.");
            var partialJson = JsonNode.Parse(fixture.Data)!;
            var partialRows = partialJson["repositories"]!.AsArray();
            partialRows.Remove(partialRows.Single(r => r!["fullName"]!.GetValue<string>().Contains("ui-ux-pro-max")));
            partialRows[0]!["stars"] = 123;
            var partialBytes = JsonSerializer.SerializeToUtf8Bytes(partialJson);
            var partial = fixture with { Data = partialBytes, Checksums = Encoding.UTF8.GetBytes(SkillIntegrity.Hash(partialBytes)[7..] + "  repository-stats.json\n" +
                SkillIntegrity.Hash(fixture.Schema)[7..] + "  schemas/repository-stats.schema.json\n") };
            var migration = Path.Combine(root, "partial"); Directory.CreateDirectory(migration);
            await File.WriteAllBytesAsync(Path.Combine(migration, "repository-stats-cache.json"), JsonSerializer.SerializeToUtf8Bytes(partial, SkillJson.Options));
            var partialTransport = new StatsTransport(partial) { SeedFixture = fixture, SeedCommit = catalog.Bundle.Commit };
            using (var supplemented = new SkillRepositoryStatsService(migration, partialTransport))
            {
                var merged = await supplemented.RefreshAsync(catalog.Bundle.Commit, false, default);
                if (merged?.Find("https://github.com/nextlevelbuilder/ui-ux-pro-max-skill") is not { FromSeed: true, Stars: not null, Forks: not null } ||
                    merged.Repositories[0].Stars != 123 || partialTransport.Calls != 3 || !merged.Bundle.Data.SequenceEqual(partial.Data))
                    throw new Exception("Partial feed/cache migration lost UI/UX pack statistics, overwrote feed values or changed verified feed bytes.");
            }
            using (var cachedSupplement = new SkillRepositoryStatsService(migration, new StatsTransport(fixture) { Offline = true }))
                if ((await cachedSupplement.CachedAsync(default))?.Find("https://github.com/nextlevelbuilder/ui-ux-pro-max-skill")?.Stars is null)
                    throw new Exception("Catalog supplement was not preserved for offline use.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        Console.WriteLine("PASS catalog 0.7.0, independent pack counts, aliases, zero/unknown/stale, deterministic local sorting, verified stats, single-flight, cancellation, offline/LKG/backup and seed fallback");
    }
    private sealed class StatsTransport(SkillStatsBundle fixture) : ISkillTransport
    {
        internal int Calls;
        internal bool Offline, Corrupt, FailFeed;
        internal string Commit = fixture.Commit;
        internal SkillStatsBundle? SeedFixture;
        internal string? SeedCommit;
        public async Task<SkillResponse> GetAsync(Uri uri, int maximumBytes, string? etag, string? modified, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls); await Task.Delay(10, ct);
            if (Offline || FailFeed && uri.Host == "api.github.com") throw new HttpRequestException("Controlled offline");
            if (uri.Host == "api.github.com") return new(JsonSerializer.SerializeToUtf8Bytes(new { @object = new { sha = Commit } }), "\"etag\"");
            if (uri.AbsolutePath.EndsWith("repository-stats.sha256")) return new(fixture.Checksums!);
            if (uri.AbsolutePath.EndsWith("schemas/repository-stats.schema.json")) return new(fixture.Schema);
            if (uri.AbsolutePath.EndsWith("repository-stats.json")) return new(SeedFixture is not null && uri.AbsolutePath.Contains("/" + SeedCommit + "/") ? SeedFixture.Data : Corrupt ? [1] : fixture.Data);
            throw new InvalidDataException("Unexpected statistics request.");
        }
    }
}
