using System.IO;
using System.Text.Json;

namespace RtlTerminal.Skills;

internal static class SkillActivity
{
    internal static int Views, Services, DiskReads, NetworkRequests, Parses, Workers;
}

internal static class SkillJson
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { MaxDepth = 64 };
    internal static JsonElement Parse(byte[] bytes)
    {
        Interlocked.Increment(ref SkillActivity.Parses);
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        CheckDuplicates(doc.RootElement);
        return doc.RootElement.Clone();
    }
    private static void CheckDuplicates(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in node.EnumerateObject())
            { if (!names.Add(p.Name)) throw new InvalidDataException("Duplicate JSON property."); CheckDuplicates(p.Value); }
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) CheckDuplicates(value);
    }
    internal static string Text(this JsonElement node, string key) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    internal static JsonElement[] Array(this JsonElement node, string key) => node.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [];
}

internal sealed record SkillEntry(JsonElement Data)
{
    internal SkillLocalProfile? LocalProfile { get; init; }
    internal string Id => Data.Text("id");
    internal string Name => Data.Text("name");
    internal string DisplayName => Data.Text("displayName");
    internal string Description => Data.Text("description");
    internal string Publisher => Data.GetProperty("publisher").Text("name");
    internal string PublisherId => Data.GetProperty("publisher").Text("id");
    internal string Category => Data.Text("category");
    internal bool Featured => Data.GetProperty("featured").GetBoolean() && Status == "active";
    internal string Status => Data.Text("status");
    internal JsonElement Source => Data.GetProperty("source");
    internal JsonElement Integrity => Source.GetProperty("integrity");
    internal string ContentId => Integrity.Text("contentId");
    internal string Revision => Source.Text("commit");
    internal string SourceIdentity => Data.TryGetProperty("identity", out var identity) ? identity.Text("sourceId") + ":" + identity.Text("sourcePath") : Source.Text("repository") + ":" + Source.Text("path");
    internal string Compatibility(string agent) => Data.GetProperty("compatibility").Array("agents").FirstOrDefault(a => a.Text("id") == (agent switch { "claude" => "claude-code", "codex" => "openai-codex", _ => agent })).TextOrUnknown();
    private string? searchText;
    internal string SearchText => searchText ??= string.Join(" ", Name, DisplayName, Description, Publisher, Category,
        string.Join(" ", Data.Array("tags").Select(t => t.GetString())));
}

internal static class SkillCompatibility
{
    internal static string TextOrUnknown(this JsonElement item) => item.ValueKind == JsonValueKind.Object ? item.Text("status") : "unknown";
}

// Persist bytes, not a reserialized payload: hashes always cover original bytes.
internal sealed record SkillBundle(byte[] Snapshot, Dictionary<string, byte[]> Files, string Commit,
    DateTimeOffset FetchedAt, DateTimeOffset LastChecked, string? ETag = null, string? LastModified = null,
    string Channel = SkillCatalogChannel.Legacy);

internal sealed class SkillCatalog(SkillBundle bundle, JsonElement snapshot, SkillEntry[] skills,
    JsonElement[] categories, JsonElement[] packs, JsonElement[] sources)
{
    internal SkillBundle Bundle { get; } = bundle;
    internal JsonElement Snapshot { get; } = snapshot;
    internal SkillEntry[] Skills { get; } = skills;
    internal JsonElement[] Categories { get; } = categories;
    internal JsonElement[] Packs { get; } = packs;
    internal JsonElement[] Sources { get; } = sources;
    internal string Version => Snapshot.Text("catalogVersion");
    internal string ContentId => Snapshot.Text("contentId");
    internal bool NeedsAutomaticRefresh => Sources.First(s => s.Text("id") == "rtl-terminal-skills").GetProperty("refreshPolicy").Text("mode") != "manual" && DateTimeOffset.UtcNow - Bundle.LastChecked > Freshness;
    internal TimeSpan Freshness
    {
        get
        {
            var native = Sources.First(s => s.Text("id") == "rtl-terminal-skills");
            return TimeSpan.FromHours(Math.Clamp(native.GetProperty("refreshPolicy").GetProperty("maxAgeHours").GetDouble(), 1, 168));
        }
    }
    internal IEnumerable<SkillEntry> Search(string query, string? category = null, string? publisher = null,
        string? agent = null, string? compatibility = null, bool featured = false, bool deprecated = false)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Skills.Where(s => (deprecated || s.Status == "active") && (!featured || s.Featured) &&
            (category is null || s.Category == category) && (publisher is null || s.PublisherId == publisher) &&
            (agent is null || compatibility is null || s.Compatibility(agent) == compatibility) &&
            terms.All(t => s.SearchText.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => s.Name.Equals(query, StringComparison.OrdinalIgnoreCase) || s.DisplayName.Equals(query, StringComparison.OrdinalIgnoreCase))
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase);
    }
}
