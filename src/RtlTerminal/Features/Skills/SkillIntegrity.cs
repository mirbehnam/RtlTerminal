using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.Skills;

internal static class SkillIntegrity
{
    internal const int MaxFileBytes = 8 * 1024 * 1024, MaxSnapshotBytes = 24 * 1024 * 1024;
    internal static readonly string[] Distribution = ["catalog.json", "categories.json", "packs.json", "sources.json",
        "schemas/catalog.schema.json", "schemas/categories.schema.json", "schemas/packs.schema.json", "schemas/sources.schema.json",
        "schemas/snapshot.schema.json", "schemas/candidates.schema.json", "schemas/discovery-sources.schema.json"];
    internal static string Hash(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool Commit(string value) => Regex.IsMatch(value, "^[0-9a-f]{40}$", RegexOptions.CultureInvariant);
    internal static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    internal static string SafePath(string path)
    {
        Require(path.Length is > 0 and <= 240 && !path.Contains('\\') && !path.StartsWith('/'), "Unsafe relative path.");
        foreach (var segment in path.Split('/'))
        {
            Require(segment.Length > 0 && segment is not "." and not ".." && !segment.EndsWith('.') && !segment.EndsWith(' ') &&
                !segment.Any(c => c < 32 || "<>:\"|?*".Contains(c)), "Unsupported Windows path.");
            Require(!Regex.IsMatch(segment.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "Reserved Windows name.");
        }
        return path;
    }
    internal static IOrderedEnumerable<JsonElement> SortManifest(IEnumerable<JsonElement> manifest) => manifest.OrderBy(m => Encoding.UTF8.GetBytes(m.Text("path")), Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b)));
    internal static string TreeHash(IEnumerable<JsonElement> entries) => Hash(Encoding.UTF8.GetBytes("sha256-tree-v1\n" +
        string.Concat(SortManifest(entries).Select(m => $"{m.Text("type")}\t{m.Text("mode")}\t{m.GetProperty("size").GetInt64()}\t{m.Text("sha256")}\t{m.Text("path")}\t{m.Text("target")}\n"))));
    internal static void Manifest(SkillEntry skill, bool forWindowsInstall)
    {
        var source = skill.Source; var integrity = skill.Integrity; var entries = integrity.Array("manifest");
        Require(Commit(skill.Revision) && integrity.Text("algorithm") == "sha256-tree-v1" && integrity.Text("scope") == "skill-root", "Unsupported skill integrity contract.");
        Require(entries.Length is > 0 and <= 2048 && entries.Length == integrity.GetProperty("fileCount").GetInt32(), "Invalid skill file inventory.");
        var names = new HashSet<string>(forWindowsInstall ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        long total = 0;
        foreach (var m in entries)
        {
            var path = m.Text("path");
            if (forWindowsInstall) SafePath(path);
            else Require(path.Length > 0 && !path.StartsWith('/') && !path.Contains('\\') && path.Split('/').All(p => p.Length > 0 && p is not "." and not ".."), "Unsafe manifest path.");
            Require(names.Add(path), "Manifest path collision.");
            if (forWindowsInstall) Require(m.Text("type") == "file" && m.Text("mode") is "100644" or "100755" && m.Text("target") == "", "Links and submodules cannot be installed.");
            var size = m.GetProperty("size").GetInt64();
            Require(size >= 0 && (!forWindowsInstall || size <= MaxFileBytes), "Skill file exceeds size limit."); total = checked(total + size);
        }
        Require(total == integrity.GetProperty("totalBytes").GetInt64() && (!forWindowsInstall || total <= 64 * 1024 * 1024), "Skill size mismatch or size limit.");
        Require(TreeHash(entries) == skill.ContentId, "Skill manifest content ID mismatch.");
        var entry = entries.SingleOrDefault(m => m.Text("path") == source.Text("entryPoint"));
        Require(entry.ValueKind == JsonValueKind.Object && entry.Text("type") == "file" && entry.Text("sha256") == source.Text("contentHash") &&
            source.Text("contentHash") == integrity.Text("entryPointHash"), "Entry-point integrity mismatch.");
        if (forWindowsInstall) Require(integrity.Array("externalPathReferences").Length == 0, "External file references require manual review.");
    }
    internal static SkillCatalog Validate(SkillBundle bundle)
    {
        Require(Commit(bundle.Commit) && bundle.Snapshot.Length <= 128 * 1024, "Invalid snapshot locator.");
        var snapshot = SkillJson.Parse(bundle.Snapshot); SkillSchema.Validate(snapshot, "snapshot");
        Require(snapshot.GetProperty("schemaVersion").GetInt32() == 2 && snapshot.Text("catalogId") == "rtl-terminal-skills" &&
            snapshot.Text("algorithm") == "sha256-files-v1" && snapshot.Text("snapshotVersion") == snapshot.Text("catalogVersion"), "Unsupported native snapshot.");
        var locator = snapshot.GetProperty("base");
        Require(locator.Text("repository") == "https://github.com/mirbehnam/RtlTerminal-Skills" &&
            (locator.Text("kind") == "branch" && locator.Text("ref") == "main" && locator.Text("commit") == "" ||
             locator.Text("kind") is "commit" or "release" && locator.Text("commit") == bundle.Commit), "Unexpected snapshot base.");
        var files = snapshot.Array("files");
        Require(files.Select(f => f.Text("path")).Order(StringComparer.Ordinal).SequenceEqual(Distribution.Order(StringComparer.Ordinal)) &&
            bundle.Files.Count == Distribution.Length && bundle.Files.Sum(f => (long)f.Value.Length) <= MaxSnapshotBytes, "Unexpected snapshot file set.");
        var aggregate = new StringBuilder();
        foreach (var file in files.OrderBy(f => f.Text("path"), StringComparer.Ordinal))
        {
            var path = file.Text("path");
            Require(bundle.Files.TryGetValue(path, out var bytes) && bytes.Length <= MaxFileBytes && bytes.LongLength == file.GetProperty("bytes").GetInt64() && Hash(bytes) == file.Text("sha256"), "Snapshot file integrity mismatch: " + path);
            aggregate.Append(path).Append('\t').Append(file.Text("sha256")).Append('\n');
        }
        Require(Hash(Encoding.UTF8.GetBytes(aggregate.ToString())) == snapshot.Text("contentId"), "Snapshot aggregate mismatch.");
        var data = new Dictionary<string, JsonElement>();
        foreach (var name in new[] { "catalog", "categories", "packs", "sources" })
        { var root = SkillJson.Parse(bundle.Files[name + ".json"]); SkillSchema.Validate(root, name); data.Add(name, root); }
        Require(data["catalog"].Text("id") == "rtl-terminal-skills" && data["catalog"].Text("catalogVersion") == snapshot.Text("catalogVersion"), "Catalog identity mismatch.");
        var skills = data["catalog"].Array("skills").Select(s => new SkillEntry(s)).ToArray();
        var categories = data["categories"].Array("categories"); var packs = data["packs"].Array("packs"); var sources = data["sources"].Array("sources");
        Require(skills.Length <= 10000 && skills.Select(s => s.Id).Distinct().Count() == skills.Length, "Duplicate or excessive skills.");
        foreach (var collection in new[] { categories, packs, sources }) Require(collection.Select(e => e.Text("id")).Distinct().Count() == collection.Length, "Duplicate catalog IDs.");
        foreach (var skill in skills)
        {
            Require(categories.Any(c => c.Text("id") == skill.Category), "Unknown category."); Manifest(skill, false);
            if (skill.Data.TryGetProperty("identity", out var identity)) Require(identity.Text("catalogEntryId") == skill.Id && identity.Text("revisionId") == skill.Revision && identity.Text("contentId") == skill.ContentId && identity.Text("sourcePath") == skill.Source.Text("path"), "Skill identity mismatch.");
            foreach (var a in skill.Data.GetProperty("compatibility").Array("agents").Concat(skill.Data.GetProperty("compatibility").Array("environments")))
                if (a.Text("status") == "verified") Require(a.Text("verifiedAt") != "" && a.Text("evidenceUrl") != "" && a.Text("environment") != "", "Unsupported verification claim.");
        }
        foreach (var pack in packs)
            Require(categories.Any(c => c.Text("id") == pack.Text("category")) && pack.Array("skills").All(id => skills.Any(s => s.Id == id.GetString() && s.Status == "active" && s.Data.GetProperty("compatibility").GetProperty("frontmatterValid").GetBoolean())), "Unresolved or inactive pack member.");
        Require(sources.Count(s => s.GetProperty("defaultEnabled").GetBoolean()) == 1 && sources.Single(s => s.GetProperty("defaultEnabled").GetBoolean()).Text("id") == "rtl-terminal-skills", "Unexpected source enablement.");
        return new(bundle, snapshot, skills, categories, packs, sources);
    }
}
