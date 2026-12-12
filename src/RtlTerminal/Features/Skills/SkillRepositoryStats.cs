using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.Skills;

internal sealed record SkillRepositoryStat(long? RepositoryId, string FullName, string RepositoryUrl, string[] Aliases,
    long? Stars, long? Forks, DateTimeOffset? FetchedAt, string Status, string Freshness)
{
    internal bool FromSeed { get; init; }
    internal bool IsStale(DateTimeOffset now) => Status == "stale" || FetchedAt is { } at && now - at > TimeSpan.FromHours(96);
    internal string Identity => RepositoryId is { } id ? "id:" + id.ToString(CultureInfo.InvariantCulture) : FullName.ToLowerInvariant();
}

internal sealed record SkillStatsBundle(byte[] Data, byte[] Schema, byte[]? Checksums, string Commit,
    DateTimeOffset LastChecked, string? ETag = null, string? LastModified = null, bool Seed = false, SkillStatsBundle? CatalogSeed = null);

// Repository popularity is optional discovery metadata, never installation or security evidence.
internal sealed class SkillRepositoryStats(SkillStatsBundle bundle, SkillRepositoryStat[] repositories)
{
    internal SkillStatsBundle Bundle { get; } = bundle;
    internal SkillRepositoryStat[] Repositories { get; } = repositories;
    private readonly Dictionary<string, SkillRepositoryStat> byName = repositories
        .SelectMany(r => r.Aliases.Append(r.FullName).Select(n => (Name: n.ToLowerInvariant(), Row: r)))
        .DistinctBy(x => x.Name).ToDictionary(x => x.Name, x => x.Row, StringComparer.Ordinal);
    internal SkillRepositoryStat? Find(string repository) => Normalize(repository) is { } key ? byName.GetValueOrDefault(key) : null;
    internal SkillRepositoryStat? Find(SkillEntry entry) => Find(entry.Source.Text("repository"));
    internal SkillRepositoryStat[] ForPack(JsonElement pack, SkillCatalog catalog) => pack.Array("skills")
        .Select(id => catalog.Skills.FirstOrDefault(s => s.Id == id.GetString()))
        .OfType<SkillEntry>().Select(s => Find(s) ?? new(null, Normalize(s.Source.Text("repository")) ?? s.Source.Text("repository"),
            s.Source.Text("repository"), [], null, null, null, "unavailable", "unknown"))
        .DistinctBy(r => r.Identity).ToArray();
    internal static string? Normalize(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || uri.UserInfo != "" || !uri.IsDefaultPort || uri.Query != "" || uri.Fragment != "") return null;
        var name = uri.AbsolutePath.Trim('/');
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return Regex.IsMatch(name, "^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9._-]{1,100}$", RegexOptions.CultureInvariant)
            ? name.ToLowerInvariant() : null;
    }
    internal static SkillRepositoryStats Validate(SkillStatsBundle bundle)
    {
        SkillIntegrity.Require(SkillIntegrity.Commit(bundle.Commit) && bundle.Data.Length is > 0 and <= 4 * 1024 * 1024 &&
            bundle.Schema.Length is > 0 and <= 128 * 1024, "Invalid repository statistics bundle.");
        if (!bundle.Seed)
        {
            SkillIntegrity.Require(bundle.Checksums is { Length: > 0 and <= 1024 }, "Missing repository statistics checksums.");
            var lines = Encoding.UTF8.GetString(bundle.Checksums!).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            SkillIntegrity.Require(lines.Length == 2, "Unexpected repository statistics file set.");
            var expected = new Dictionary<string, byte[]> { ["repository-stats.json"] = bundle.Data, ["schemas/repository-stats.schema.json"] = bundle.Schema };
            foreach (var line in lines)
            {
                var match = Regex.Match(line, "^([a-f0-9]{64})  (repository-stats.json|schemas/repository-stats.schema.json)$", RegexOptions.CultureInvariant);
                SkillIntegrity.Require(match.Success && expected.Remove(match.Groups[2].Value, out var bytes) &&
                    SkillIntegrity.Hash(bytes!) == "sha256:" + match.Groups[1].Value, "Repository statistics checksum mismatch.");
            }
            SkillIntegrity.Require(expected.Count == 0, "Incomplete repository statistics file set.");
        }
        // Remote schema is integrity-checked bytes only. Validation uses the reviewed bundled contract.
        var data = SkillJson.Parse(bundle.Data);
        SkillIntegrity.Require(data.ValueKind == JsonValueKind.Object, "Invalid repository statistics root.");
        var rows = data.Array("repositories");
        SkillIntegrity.Require(rows.Length <= 10000 && rows.All(r => r.ValueKind == JsonValueKind.Object && r.Array("aliases").Length <= 100), "Repository statistics limit exceeded.");
        SkillSchema.Validate(data, "repository-stats");
        var ids = new HashSet<long>(); var names = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<SkillRepositoryStat>();
        foreach (var row in rows)
        {
            long? Number(string key) => row.GetProperty(key).ValueKind == JsonValueKind.Null ? null : row.GetProperty(key).GetInt64();
            DateTimeOffset? Date(string key) => row.GetProperty(key).ValueKind == JsonValueKind.Null ? null : DateTimeOffset.Parse(row.Text(key), CultureInfo.InvariantCulture);
            var name = row.Text("fullName"); var status = row.Text("status"); var fresh = row.Text("freshness");
            var id = Number("repositoryId"); var stars = Number("stars"); var forks = Number("forks"); var at = Date("fetchedAt");
            var aliases = row.Array("aliases").Select(a => a.GetString()!).ToArray();
            SkillIntegrity.Require(Normalize(row.Text("repositoryUrl")) == name.ToLowerInvariant() &&
                names.Add(name.ToLowerInvariant()) && aliases.Length <= 100 && aliases.All(a => names.Add(a.ToLowerInvariant())) &&
                (id is null || ids.Add(id.Value)), "Duplicate or inconsistent repository statistics identity.");
            // Enforce the schema's conditional state invariants explicitly; the
            // small bundled-schema interpreter does not implement allOf/if/then.
            SkillIntegrity.Require(status == "unavailable"
                ? id is null && stars is null && forks is null && at is null && fresh == "unknown" && row.GetProperty("repositoryUpdatedAt").ValueKind == JsonValueKind.Null && row.GetProperty("repositoryPushedAt").ValueKind == JsonValueKind.Null
                : id is not null && stars is not null && forks is not null && at is not null && fresh == (status == "available" ? "fresh" : "stale"),
                "Inconsistent repository statistics state.");
            result.Add(new SkillRepositoryStat(id, name, row.Text("repositoryUrl"), aliases, stars, forks, at, status, fresh) { FromSeed = bundle.Seed });
        }
        if (bundle.CatalogSeed is { } seed)
        {
            SkillIntegrity.Require(!bundle.Seed && seed.Seed && seed.CatalogSeed is null, "Invalid repository statistics seed nesting.");
            foreach (var row in Validate(seed).Repositories)
            {
                var existing = result.FindIndex(r => r.RepositoryId is not null && r.RepositoryId == row.RepositoryId);
                var rowNames = row.Aliases.Append(row.FullName).Select(n => n.ToLowerInvariant()).ToArray();
                if (existing >= 0)
                {
                    // Reuse the authoritative feed observation; retain old names from the seed.
                    var current = result[existing];
                    var aliases = current.Aliases.Concat(rowNames.Where(n => n != current.FullName.ToLowerInvariant() &&
                        !result.Where((_, i) => i != existing).Any(r => r.Aliases.Append(r.FullName).Any(a => a.Equals(n, StringComparison.OrdinalIgnoreCase)))))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    result[existing] = current with { Aliases = aliases };
                }
                else if (!result.Any(r => r.Aliases.Append(r.FullName).Any(n => rowNames.Contains(n.ToLowerInvariant()))))
                    result.Add(row);
            }
        }
        return new(bundle, result.ToArray());
    }
}

internal enum SkillSort { Relevance, MostStars, MostForked, NameAscending, NameDescending, RecentlyAdded, CatalogUpdated, Publisher }
internal static class SkillOrdering
{
    internal static IEnumerable<SkillEntry> Apply(IEnumerable<SkillEntry> skills, SkillSort sort, SkillRepositoryStats? stats)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        IOrderedEnumerable<SkillEntry> ordered;
        if (sort == SkillSort.Relevance) return skills;
        if (sort is SkillSort.MostStars or SkillSort.MostForked)
        {
            long? Count(SkillEntry s) => sort == SkillSort.MostStars ? stats?.Find(s)?.Stars : stats?.Find(s)?.Forks;
            ordered = skills.OrderBy(s => Count(s) is null).ThenByDescending(Count);
        }
        else if (sort is SkillSort.RecentlyAdded or SkillSort.CatalogUpdated)
        {
            DateOnly? Date(SkillEntry s) => DateOnly.TryParseExact(s.Data.Text(sort == SkillSort.RecentlyAdded ? "addedAt" : "updatedAt"),
                "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value : null;
            ordered = skills.OrderBy(s => Date(s) is null).ThenByDescending(Date);
        }
        else if (sort == SkillSort.Publisher) ordered = skills.OrderBy(s => s.Publisher, comparer);
        else if (sort == SkillSort.NameDescending) return skills.OrderByDescending(s => s.DisplayName, comparer).ThenBy(s => s.Id, StringComparer.Ordinal);
        else ordered = skills.OrderBy(s => s.DisplayName, comparer);
        return ordered.ThenBy(s => s.DisplayName, comparer).ThenBy(s => s.Id, StringComparer.Ordinal);
    }
}
