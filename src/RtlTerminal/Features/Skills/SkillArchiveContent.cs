using System.IO;
using System.IO.Compression;
using RtlTerminal.Downloads;

namespace RtlTerminal.Skills;

internal interface ISkillArchiveTransport
{
    Task PrepareAsync(SkillEntry skill, Dictionary<string, byte[]> content, CancellationToken ct);
}

// A reviewed large-source optimization. Metadata transport origins are unchanged.
// Only this exact repository/root can use this policy; archive bytes are never executed.
internal static class SkillArchiveContent
{
    internal static Uri FileUri(SkillEntry skill, string relative) => new("https://raw.githubusercontent.com/" +
        string.Join('/', (new Uri(skill.Source.Text("repository")).AbsolutePath.Trim('/') + "/" + skill.Revision + "/" + relative).Split('/').Select(Uri.EscapeDataString)));

    internal static async Task LoadAsync(DownloadService downloads, SkillEntry skill, Dictionary<string, byte[]> content,
        CancellationToken ct, IProgress<DownloadProgress>? progress = null, string? cacheDirectory = null)
    {
        SkillIntegrity.Require(SkillIntegrity.IsCppSkill(skill), "This source has no reviewed archive provider.");
        SkillIntegrity.Manifest(skill, true);
        var files = skill.Integrity.Array("manifest").Select(f => (Path: skill.Source.Text("path") + "/" + f.Text("path"),
            Size: f.GetProperty("size").GetInt64(), Hash: f.Text("sha256"))).ToList();
        var license = skill.Data.GetProperty("license");
        if (!files.Any(f => f.Path == license.Text("path"))) files.Add((license.Text("path"), -1, license.Text("evidenceHash")));
        if (files.All(f => content.ContainsKey(FileUri(skill, f.Path).AbsoluteUri))) return;
        var request = new DownloadRequest(new("https://codeload.github.com/petergpt/cpp-3d-styles/zip/" + skill.Revision),
            new("skills-reviewed-cpp-archive-v1", ["codeload.github.com"]) { Deadline = TimeSpan.FromMinutes(5) }, 60_000_000);
        var cache = new ArtifactCache(downloads, cacheDirectory);
        using var artifact = await cache.FetchAsync(request, "cpp-skill-source", skill.Revision, ct, progress, resume: false).ConfigureAwait(false);
        using var archive = ZipFile.OpenRead(artifact.Path);
        SkillIntegrity.Require(archive.Entries.Count <= 10000, "Source archive has too many entries.");
        var entries = archive.Entries.ToLookup(e => e.FullName, StringComparer.Ordinal);
        var prefix = "cpp-3d-styles-" + skill.Revision + "/";
        var verified = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested(); SkillIntegrity.SafePath(file.Path);
            var matches = entries[prefix + file.Path].ToArray();
            SkillIntegrity.Require(matches.Length == 1, "Pinned source file is missing or duplicated in archive.");
            var entry = matches[0]; var kind = (entry.ExternalAttributes >> 16) & 0xF000;
            SkillIntegrity.Require(kind is 0 or 0x8000 && !entry.FullName.EndsWith('/') && entry.Length <= SkillIntegrity.FileLimit(skill) &&
                (file.Size < 0 || file.Size == entry.Length) && (total += entry.Length) <= SkillIntegrity.TotalLimit(skill), "Unsafe source archive entry or size limit.");
            var bytes = new byte[checked((int)entry.Length)];
            using var input = entry.Open(); await input.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
            SkillIntegrity.Require(input.ReadByte() == -1 && SkillIntegrity.Hash(bytes) == file.Hash, "Pinned archive file integrity mismatch.");
            verified.Add(FileUri(skill, file.Path).AbsoluteUri, bytes);
        }
        ct.ThrowIfCancellationRequested();
        foreach (var item in verified) content[item.Key] = item.Value;
    }
}
