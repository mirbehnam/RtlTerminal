using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.Skills;

internal static class SkillIntegrity
{
    internal const int MaxFileBytes = 8 * 1024 * 1024, MaxSnapshotBytes = 24 * 1024 * 1024;
    internal const int MaxManifestEntries = 4000;
    internal const string CppSkillId = "petergpt/cpp-3d-styles/code-to-video-cpp";
    internal const int CppFileLimit = 3_000_000;
    internal const long CppTotalLimit = 60_000_000, DefaultTotalLimit = 64L * 1024 * 1024;
    internal static bool IsCppSkill(SkillEntry skill) => skill.Id == CppSkillId &&
        skill.Source.Text("repository") == "https://github.com/petergpt/cpp-3d-styles" && skill.Source.Text("path") == "skills/code-to-video-cpp";
    internal static int FileLimit(SkillEntry skill) => IsCppSkill(skill) ? CppFileLimit : MaxFileBytes;
    internal static long TotalLimit(SkillEntry skill) => IsCppSkill(skill) ? CppTotalLimit : DefaultTotalLimit;
    internal static readonly string[] Distribution = ["catalog.json", "categories.json", "packs.json", "sources.json",
        "schemas/catalog.schema.json", "schemas/categories.schema.json", "schemas/packs.schema.json", "schemas/sources.schema.json",
        "schemas/snapshot.schema.json", "schemas/candidates.schema.json", "schemas/discovery-sources.schema.json"];
    internal static string Hash(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool Commit(string value) => value is not null && Regex.IsMatch(value, "^[0-9a-f]{40}$", RegexOptions.CultureInvariant);
    internal static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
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
        Require(entries.Length is > 0 and <= MaxManifestEntries && entries.Length == integrity.GetProperty("fileCount").GetInt32(), "Invalid skill file inventory.");
        var names = new HashSet<string>(forWindowsInstall ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var casing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var m in entries)
        {
            var path = m.Text("path");
            if (forWindowsInstall)
            {
                SafePath(path); Require(!path.Equals(".rtl-terminal-managed", StringComparison.OrdinalIgnoreCase) && !path.Equals(".rtl-upstream-license", StringComparison.OrdinalIgnoreCase), "Reserved management marker name.");
                var prefix = "";
                foreach (var segment in path.Split('/'))
                {
                    prefix = prefix == "" ? segment : prefix + "/" + segment;
                    Require(!casing.TryGetValue(prefix, out var existing) || existing == prefix, "Case-insensitive directory collision.");
                    casing[prefix] = prefix;
                }
            }
            else Require(path.Length > 0 && !path.StartsWith('/') && !path.Contains('\\') && path.Split('/').All(p => p.Length > 0 && p is not "." and not ".."), "Unsafe manifest path.");
            Require(names.Add(path), "Manifest path collision.");
            if (forWindowsInstall) Require(m.Text("type") == "file" && m.Text("mode") is "100644" or "100755" && m.Text("target") == "", "Links and submodules cannot be installed.");
            var size = m.GetProperty("size").GetInt64();
            Require(size >= 0 && (!(forWindowsInstall || IsCppSkill(skill)) || size <= FileLimit(skill)), "Skill file exceeds size limit."); total = checked(total + size);
        }
        Require(total == integrity.GetProperty("totalBytes").GetInt64() && (!(forWindowsInstall || IsCppSkill(skill)) || total <= TotalLimit(skill)), "Skill size mismatch or size limit.");
        if (forWindowsInstall)
            foreach (var path in names)
                for (var slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
                    Require(!names.Contains(path[..slash]), "File and directory path collision.");
        Require(TreeHash(entries) == skill.ContentId, "Skill manifest content ID mismatch.");
        Require(entries.Count(m => m.Text("type") == "symlink") == integrity.GetProperty("symlinkCount").GetInt32() && entries.Count(m => m.Text("type") == "submodule") == integrity.GetProperty("submoduleCount").GetInt32(), "Special-file inventory mismatch.");
        var entry = entries.SingleOrDefault(m => m.Text("path") == source.Text("entryPoint"));
        Require(entry.ValueKind == JsonValueKind.Object && entry.Text("type") == "file" && entry.Text("sha256") == source.Text("contentHash") &&
            source.Text("contentHash") == integrity.Text("entryPointHash"), "Entry-point integrity mismatch.");
        // References are metadata only; never fetch or execute their targets.
    }
    internal static SkillCatalog Validate(SkillBundle bundle, string channel = SkillCatalogChannel.Legacy)
    {
        SkillCatalogChannel.Validate(channel);
        Require(bundle.Channel == channel, "Catalog cache channel mismatch.");
        Require(Commit(bundle.Commit) && bundle.Snapshot is { Length: > 0 and <= 128 * 1024 } && bundle.Files is not null && bundle.Files.Values.All(v => v is not null), "Invalid snapshot locator.");
        var snapshot = SkillJson.Parse(bundle.Snapshot); SkillSchema.Validate(snapshot, "snapshot");
        Require(snapshot.GetProperty("schemaVersion").GetInt32() == 2 && snapshot.Text("catalogId") == "rtl-terminal-skills" &&
            snapshot.Text("algorithm") == "sha256-files-v1" && snapshot.Text("snapshotVersion") == snapshot.Text("catalogVersion"), "Unsupported native snapshot.");
        var locator = snapshot.GetProperty("base");
        Require(locator.Text("repository") == "https://github.com/mirbehnam/RtlTerminal-Skills" &&
            (locator.Text("kind") == "branch" && locator.Text("ref") == channel && locator.Text("commit") == "" ||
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
        // Only the historical schema may omit profiles. A missing field in a new
        // snapshot cannot silently switch it to the legacy dependency path.
        var historical = Hash(bundle.Files["schemas/catalog.schema.json"]) ==
            "sha256:e4dbc72606ccc8947b0325bc65d1d2d04b3e391f872b8ab254c2253f2fcaf3d7";
        var skills = data["catalog"].Array("skills").Select(s =>
        {
            var entry = new SkillEntry(s);
            return entry with { LocalProfile = SkillLocalProfile.Read(entry, historical) };
        }).ToArray();
        var categories = data["categories"].Array("categories"); var packs = data["packs"].Array("packs"); var sources = data["sources"].Array("sources");
        Require(skills.Length <= 10000 && skills.Select(s => s.Id).Distinct().Count() == skills.Length, "Duplicate or excessive skills.");
        foreach (var collection in new[] { categories, packs, sources }) Require(collection.Select(e => e.Text("id")).Distinct().Count() == collection.Length, "Duplicate catalog IDs.");
        foreach (var skill in skills)
        {
            Require(categories.Any(c => c.Text("id") == skill.Category), "Unknown category."); Manifest(skill, false);
            if (skill.Data.TryGetProperty("identity", out var identity)) Require(identity.Text("logicalId") == skill.Id && identity.Text("catalogEntryId") == skill.Id && identity.Text("revisionId") == skill.Revision && identity.Text("contentId") == skill.ContentId && identity.Text("sourcePath") == skill.Source.Text("path"), "Skill identity mismatch.");
            foreach (var a in skill.Data.GetProperty("compatibility").Array("agents"))
                if (a.Text("status") == "verified") Require(a.Text("verifiedAt") != "" && a.Text("evidenceUrl") != "" && a.Text("environment") != "", "Unsupported verification claim.");
            foreach (var environment in skill.Data.GetProperty("compatibility").Array("environments"))
                if (environment.Text("status") == "verified") Require(environment.Text("verifiedAt") != "" && environment.Text("evidenceUrl") != "", "Unsupported environment verification claim.");
            ValidateClaims(skill);
        }
        foreach (var pack in packs)
            Require(categories.Any(c => c.Text("id") == pack.Text("category")) && pack.Array("skills").All(id => skills.Any(s => s.Id == id.GetString() && s.Status == "active" && s.Data.GetProperty("compatibility").GetProperty("frontmatterValid").GetBoolean())), "Unresolved or inactive pack member.");
        Require(sources.Count(s => s.GetProperty("defaultEnabled").GetBoolean()) == 1 && sources.Single(s => s.GetProperty("defaultEnabled").GetBoolean()).Text("id") == "rtl-terminal-skills", "Unexpected source enablement.");
        return new(bundle, snapshot, skills, categories, packs, sources);
    }
    private static void ValidateClaims(SkillEntry skill)
    {
        var source = skill.Source; var security = skill.Data.GetProperty("security"); var license = skill.Data.GetProperty("license");
        var review = security.Text("reviewStatus"); var manual = security.GetProperty("manualReview");
        if (review == "reviewed") Require(security.Text("reviewedCommit") == skill.Revision && security.Text("reviewedAt") != "" && manual.Text("status") == "reviewed" && manual.Text("reviewer") != "" && manual.Text("reviewedAt") != "", "Stale manual review claim.");
        if (review == "not-reviewed") Require(security.Text("reviewedCommit") == "" && security.Text("reviewedAt") == "", "Unexpected review evidence.");
        if (review == "flagged") Require(security.Array("knownConcerns").Length > 0, "Flagged skill lacks explanation.");
        var structural = security.GetProperty("structuralValidation");
        if (structural.Text("status") == "passed") Require(structural.Text("commit") == skill.Revision && structural.Text("checkedAt") != "", "Stale structural evidence.");
        if (review == "metadata-checked") Require(structural.Text("status") == "passed", "Invalid metadata review claim.");
        var scan = security.GetProperty("automatedScan"); var scanStatus = scan.Text("status");
        if (scanStatus is "completed" or "partial")
        {
            Require(scan.Text("commit") == skill.Revision && scan.Text("tool") != "" && scan.Text("checkedAt") != "", "Stale automated scan evidence.");
            if (scan.TryGetProperty("summary", out var summary))
                foreach (var level in new[] { "info", "low", "medium", "high", "critical" })
                    Require(summary.GetProperty(level).GetInt32() == scan.Array("findings").Count(f => f.Text("severity") == level), "Scan findings summary mismatch.");
            if (scan.TryGetProperty("coverage", out var coverage))
            {
                var incomplete = coverage.GetProperty("incomplete").GetBoolean();
                Require(coverage.GetProperty("complete").GetBoolean() != incomplete &&
                    coverage.GetProperty("scannedFiles").GetInt32() == scan.GetProperty("scannedFiles").GetInt32() &&
                    coverage.GetProperty("eligibleFiles").GetInt32() >= scan.GetProperty("scannedFiles").GetInt32() &&
                    (scanStatus != "completed" || !incomplete) && (scanStatus != "partial" || incomplete && review == "flagged"), "Invalid scan coverage claim.");
            }
        }
        if (scan.Array("findings").Any(f => f.Text("severity") is "high" or "critical")) Require(review == "flagged" && security.Array("knownConcerns").Length > 0, "Unflagged high severity finding.");
        if (security.GetProperty("scriptCount").ValueKind == JsonValueKind.Number && security.GetProperty("containsScripts").ValueKind is JsonValueKind.True or JsonValueKind.False)
            Require(security.GetProperty("containsScripts").GetBoolean() == (security.GetProperty("scriptCount").GetInt32() > 0), "Script inventory mismatch.");
        if (security.Text("networkRequirements") == "required") Require(security.Array("externalServices").Length > 0, "Missing network requirements.");
        if (security.Text("elevatedPrivileges") == "required") Require(security.Array("knownConcerns").Length > 0, "Missing privilege explanation.");
        if (security.GetProperty("publisherVerification").Text("status") == "verified") Require(security.GetProperty("publisherVerification").Text("evidenceUrl") != "", "Missing publisher evidence.");
        if (license.Text("status") == "declared") Require(license.Text("spdx") != "" && license.Text("path") == source.Text("licensePath") && license.Text("url").Contains("/" + skill.Revision + "/", StringComparison.Ordinal), "License evidence is not commit-pinned.");
        if (license.Text("verificationStatus") == "matched") Require(license.Text("verifiedCommit") == skill.Revision && license.Text("evidenceHash") != "", "Stale license verification.");
        var deps = skill.Data.GetProperty("dependencies");
        if (deps.Text("status") == "unverified") Require(deps.Array("required").Length == 0 && deps.Array("optional").Length == 0, "Unverified dependency claims.");
    }
}
