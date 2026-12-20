using System.IO;
using System.Text.Json;
using RtlTerminal.AI;

namespace RtlTerminal.Skills;

internal sealed record SkillTarget(string AgentId, string AgentName, string Root, string Environment = "Windows", string Scope = "User", string? ProjectDirectory = null);
internal sealed record SkillInstallRecord(string InstallationId, string SkillId, string Name, string Publisher, string SourceIdentity,
    string Revision, string ContentId, string CatalogVersion, string AgentId, string Environment, string Scope, string Destination,
    DateTimeOffset InstalledAt, JsonElement Manifest, string State = "Installed", string Verification = "Bytes and paths verified; POSIX modes not verified", string? ProjectDirectory = null, string? OwnerId = null, string? PreviousContentBackup = null, SkillReview? Review = null, string? UpdateBackupId = null);

internal sealed partial class SkillInstallService
{
    private readonly string recordsPath;
    private readonly string home;
    private readonly string localData;
    private readonly ISkillTransport transport;
    internal string PackStatusCachePath => Path.Combine(localData, "RtlTerminal", "Cache", "AI", "Skills", "pack-status-cache.json");
    private static readonly SemaphoreSlim mutations = new(1, 1);
    internal SkillInstallService(ISkillTransport transport, string? dataDirectory = null, string? home = null)
    {
        this.transport = transport; this.home = Path.GetFullPath(home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        localData = home is null ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : Path.Combine(this.home, "AppData", "Local");
        recordsPath = Path.Combine(dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "AI", "Skills"), "installed.json");
    }
    internal SkillTarget? Target(string agent, string? projectDirectory = null)
    {
        if (projectDirectory is not null)
        {
            if (!Path.IsPathFullyQualified(projectDirectory) || projectDirectory.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            var project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDirectory));
            if (project.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            if (project == Path.GetPathRoot(project)) return null;
            var folder = agent switch { "codex" or "antigravity" or "shared" => ".agents", "claude" => ".claude", "opencode" => ".opencode", "mimo" => ".mimocode", _ => null };
            if (folder is null) return null;
            var name = agent == "shared" ? "Shared Agent Skills" : RtlTerminal.AI.AgentCatalog.All.First(a => a.Id == agent).Name;
            return new(agent, name, Path.Combine(project, folder, "skills"), Scope: "Project", ProjectDirectory: project);
        }
        return agent switch
        {
        "shared" => new(agent, "Shared Agent Skills", Path.Combine(home, ".agents", "skills")),
        "codex" when string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_HOME")) => new(agent, "Codex", Path.Combine(home, ".agents", "skills")),
        "claude" when string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")) => new(agent, "Claude Code", Path.Combine(home, ".claude", "skills")),
        "opencode" when string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")) => new(agent, "OpenCode", Path.Combine(home, ".config", "opencode", "skills")),
        "mimo" when string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MIMOCODE_HOME")) => new(agent, "MiMo Code", Path.Combine(localData, "mimocode", "skills")),
        // Documented CLI discovery root retained for both legacy and modern CLI versions.
        "antigravity" => new(agent, "Antigravity CLI", Path.Combine(home, ".gemini", "antigravity-cli", "skills")),
        _ => null
        };
    }
    internal SkillTarget[] AllowedTargets(string agent, string? project = null)
    {
        var targets = new List<SkillTarget>();
        if (Target(agent, project) is { } primary) targets.Add(primary);
        if (agent == "antigravity" && project is null)
            targets.Add(new(agent, "Antigravity CLI", Path.Combine(home, ".gemini", "config", "skills")));
        return targets.ToArray();
    }
    internal SkillTarget[] UniversalTargets(SkillEntry entry, string? project = null) =>
        new[] { "shared", "claude", "codex", "opencode", "antigravity", "mimo" }
        .Where(id => id == "shared" || entry.Compatibility(id) != "incompatible")
        .SelectMany(id => AllowedTargets(id, project)).Distinct().ToArray();
    internal static string? BlockReason(SkillEntry skill)
    {
        if (skill.LocalProfile is { Reviewed: false }) return "No reviewed local profile";
        try
        {
            SkillIntegrity.Require(skill.Status == "active" && skill.Source.Text("type") == "git" && skill.Source.Text("provider") == "github", "This source or lifecycle cannot be installed.");
            SkillIntegrity.Require(Uri.TryCreate(skill.Source.Text("repository"), UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "github.com" && uri.UserInfo == "" && uri.IsDefaultPort && uri.Query == "" && uri.Fragment == "" &&
                uri.AbsolutePath.Trim('/').Split('/').Length == 2, "Only pinned GitHub repositories are supported.");
            SkillIntegrity.SafePath(skill.Source.Text("path")); SkillIntegrity.SafePath(skill.Name);
            SkillIntegrity.Manifest(skill, true);
            var license = skill.Data.GetProperty("license");
            SkillIntegrity.Require(license.Text("status") == "declared" && license.Text("spdx") != "" && license.Text("verificationStatus") == "matched" && license.Text("verifiedCommit") == skill.Revision, "A verified declared license is required.");
            var licensePath = license.Text("path"); var sourcePath = skill.Source.Text("path") + "/";
            SkillIntegrity.SafePath(licensePath);
            SkillIntegrity.Require(licensePath.StartsWith(sourcePath, StringComparison.Ordinal) &&
                skill.Integrity.Array("manifest").Any(m => m.Text("path") == licensePath[sourcePath.Length..]) ||
                !licensePath.StartsWith(sourcePath, StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(license.Text("evidenceHash"), "^sha256:[a-f0-9]{64}$"), "A verifiable pinned license is required.");
            var security = skill.Data.GetProperty("security");
            SkillIntegrity.Require(security.Text("reviewStatus") != "flagged", "Flagged skills require manual review.");
            SkillIntegrity.Require(skill.Data.GetProperty("compatibility").GetProperty("frontmatterValid").GetBoolean(), "Invalid skill entry point.");
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or InvalidOperationException) { return ex.Message; }
    }
    internal async Task<SkillInstallRecord[]> ReadAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref SkillActivity.DiskReads);
        if (!File.Exists(recordsPath)) return [];
        SkillIntegrity.Require(new FileInfo(recordsPath).Length <= 16 * 1024 * 1024, "Managed inventory exceeds size limit.");
        var records = JsonSerializer.Deserialize<SkillInstallRecord[]>(await File.ReadAllBytesAsync(recordsPath, ct).ConfigureAwait(false), SkillJson.Options)
            ?? throw new InvalidDataException("Managed inventory could not be read. It has not been overwritten.");
        SkillIntegrity.Require(records.Length <= 2000 && records.Select(r => r.InstallationId).Distinct().Count() == records.Length, "Invalid managed inventory.");
        return records;
    }
    private Task SaveAsync(IEnumerable<SkillInstallRecord> records, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(records, SkillJson.Options);
        SkillIntegrity.Require(bytes.Length <= 16 * 1024 * 1024, "Managed inventory exceeds size limit.");
        return SkillStorage.AtomicWriteAsync(recordsPath, bytes, ct);
    }

    // Repair an absent managed destination without adopting or deleting any files.
    // Shared-root associations are removed together and recreated by normal installation.
    internal async Task ForgetMissingAsync(SkillInstallRecord selected, CancellationToken ct)
    {
        await mutations.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var lease = LockInventory();
            var records = await ReadRecoveringAsync(ct).ConfigureAwait(false);
            var record = records.Single(r => r.InstallationId == selected.InstallationId);
            var destination = ValidateDestination(record); NoLinks(destination);
            SkillIntegrity.Require(!Directory.Exists(destination) && !File.Exists(destination), "Existing files require review");
            var owner = record.OwnerId ?? record.InstallationId;
            await SaveAsync(records.Where(r => !string.Equals(r.Destination, destination, StringComparison.OrdinalIgnoreCase) ||
                r.SkillId != record.SkillId || r.SourceIdentity != record.SourceIdentity || (r.OwnerId ?? r.InstallationId) != owner), ct).ConfigureAwait(false);
        }
        finally { mutations.Release(); }
    }
    private FileStream LockInventory()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(recordsPath)!);
        return new FileStream(recordsPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    internal async Task<SkillInstallRecord> InstallAsync(SkillEntry skill, SkillTarget target, string catalogVersion, CancellationToken ct, IProgress<string>? progress = null, Dictionary<string, byte[]>? verifiedContent = null, bool preserveExisting = false)
    {
        await mutations.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var owned = LockInventory();
            var records = await ReadRecoveringAsync(ct).ConfigureAwait(false);
            if (BlockReason(skill) is { } blocked) throw new InvalidDataException(blocked);
            var approved = AllowedTargets(target.AgentId, target.ProjectDirectory);
            SkillIntegrity.Require(approved.Contains(target) && target.Environment == "Windows" && (target.AgentId == "shared" || skill.Compatibility(target.AgentId) != "incompatible"), "Unsupported installation target.");
            if (target.ProjectDirectory is not null) SkillIntegrity.Require(Directory.Exists(target.ProjectDirectory), "The project directory is no longer available.");
            var root = Path.GetFullPath(target.Root); NoLinks(root);
            Directory.CreateDirectory(root); NoLinks(root);
            var destination = Path.Combine(root, skill.Name);
            var shared = records.FirstOrDefault(r => string.Equals(r.Destination, destination, StringComparison.OrdinalIgnoreCase));
            if (shared is not null && shared.State == "Installed" && shared.SkillId == skill.Id && shared.SourceIdentity == skill.SourceIdentity && shared.ContentId == skill.ContentId && shared.Revision == skill.Revision &&
                !records.Any(r => r.Destination == shared.Destination && r.AgentId == target.AgentId))
            {
                await VerifyAsync(shared, ct).ConfigureAwait(false);
                var association = shared with { InstallationId = Guid.NewGuid().ToString("N"), AgentId = target.AgentId, OwnerId = shared.OwnerId ?? shared.InstallationId };
                await SaveAsync(records.Append(association), ct).ConfigureAwait(false);
                return association;
            }
            SkillIntegrity.Require(!records.Any(r => string.Equals(r.Destination, destination, StringComparison.OrdinalIgnoreCase)), "A managed or interrupted installation already owns this destination. Inspect its record first.");
            SkillIntegrity.Require(!File.Exists(destination) && (!Directory.Exists(destination) || preserveExisting), "Destination already exists. Existing skills are never adopted or overwritten.");
            var backup = preserveExisting && Directory.Exists(destination)
                ? Path.Combine(Path.GetDirectoryName(root)!, ".rtl-skill-backups", skill.Name + "-" + Guid.NewGuid().ToString("N")) : null;
            var (installedManifest, notice, content) = await PreparePayloadAsync(skill, verifiedContent, ct).ConfigureAwait(false);
            var id = Guid.NewGuid().ToString("N"); var staging = Path.Combine(root, ".rtl-stage-" + id);
            var record = new SkillInstallRecord(id, skill.Id, skill.DisplayName, skill.Publisher, skill.SourceIdentity, skill.Revision, skill.ContentId,
                catalogVersion, target.AgentId, "Windows", target.Scope, destination, DateTimeOffset.UtcNow, installedManifest, "Pending", ProjectDirectory: target.ProjectDirectory, PreviousContentBackup: backup, Review: SkillReview.From(skill));
            var moved = false; var journaled = false;
            try
            {
                // Persist ownership before creating even a partial staging tree.
                await SaveAsync(records.Append(record), ct).ConfigureAwait(false); journaled = true;
                await WritePayloadAsync(skill, record, staging, notice, content, ct, progress).ConfigureAwait(false);
                // Durable intent precedes publish. Interrupted intents remain visible
                // in Installed and are never silently adopted or removed.
                ct.ThrowIfCancellationRequested(); NoLinks(root); NoLinks(destination);
                if (backup is not null)
                {
                    NoLinks(backup); Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    Directory.Move(destination, backup);
                }
                Directory.Move(staging, destination); moved = true;
                await VerifyAsync(record, ct, progress: progress).ConfigureAwait(false);
                record = record with { State = "Installed" };
                await SaveAsync(records.Append(record), CancellationToken.None).ConfigureAwait(false);
                return record;
            }
            catch
            {
                // Compensating rollback is restricted to this operation's new tree.
                if (moved) { NoLinks(destination); Directory.Move(destination, staging); }
                if (backup is not null && Directory.Exists(backup))
                {
                    NoLinks(backup); NoLinks(destination);
                    Directory.Move(backup, destination);
                }
                if (journaled) await SaveAsync(records, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally { if (Directory.Exists(staging)) DeleteTree(staging, root); }
        }
        finally { mutations.Release(); }
    }
    private async Task<(JsonElement Manifest, byte[]? Notice, Dictionary<string, byte[]>? Content)> PreparePayloadAsync(
        SkillEntry skill, Dictionary<string, byte[]>? verifiedContent, CancellationToken ct)
    {
        var installedManifest = skill.Integrity.Clone();
        if (SkillIntegrity.IsCppSkill(skill) && transport is ISkillArchiveTransport archive)
        {
            verifiedContent ??= new(StringComparer.Ordinal);
            await archive.PrepareAsync(skill, verifiedContent, ct).ConfigureAwait(false);
        }
        byte[]? notice = null;
        var license = skill.Data.GetProperty("license");
        var licensePath = license.Text("path");
        if (!licensePath.StartsWith(skill.Source.Text("path") + "/", StringComparison.Ordinal))
        {
            var uri = new Uri("https://raw.githubusercontent.com/" + new Uri(skill.Source.Text("repository")).AbsolutePath.Trim('/') + "/" + skill.Revision + "/" + string.Join('/', licensePath.Split('/').Select(Uri.EscapeDataString)));
            if (verifiedContent is null || !verifiedContent.TryGetValue(uri.AbsoluteUri, out notice))
                notice = (await transport.GetAsync(uri, SkillIntegrity.FileLimit(skill), null, null, ct).ConfigureAwait(false)).Bytes;
            SkillIntegrity.Require(notice.Length <= SkillIntegrity.FileLimit(skill) &&
                (!SkillIntegrity.IsCppSkill(skill) || skill.Integrity.GetProperty("totalBytes").GetInt64() + notice.LongLength <= SkillIntegrity.TotalLimit(skill)), "License exceeds skill size limit.");
            SkillIntegrity.Require(SkillIntegrity.Hash(notice) == license.Text("evidenceHash"), "Pinned upstream license hash mismatch.");
            if (verifiedContent is not null) verifiedContent[uri.AbsoluteUri] = notice;
            var node = System.Text.Json.Nodes.JsonNode.Parse(installedManifest.GetRawText())!;
            node["manifest"]!.AsArray().Add(JsonSerializer.SerializeToNode(new { path = ".rtl-upstream-license", type = "file", mode = "100644", size = notice.Length, sha256 = SkillIntegrity.Hash(notice), target = (string?)null }));
            installedManifest = JsonSerializer.SerializeToElement(node);
        }
        return (installedManifest, notice, verifiedContent);
    }

    private async Task WritePayloadAsync(SkillEntry skill, SkillInstallRecord record, string staging, byte[]? notice,
        Dictionary<string, byte[]>? verifiedContent, CancellationToken ct, IProgress<string>? progress)
    {
        Directory.CreateDirectory(staging);
        await File.WriteAllTextAsync(Path.Combine(staging, ".rtl-terminal-managed"), record.OwnerId ?? record.InstallationId, ct).ConfigureAwait(false);
        foreach (var file in record.Manifest.Array("manifest"))
        {
            ct.ThrowIfCancellationRequested(); progress?.Report(file.Text("path"));
            var uri = new Uri(skill.Source.Text("repository"));
            var rawPath = uri.AbsolutePath.Trim('/') + "/" + skill.Revision + "/" + skill.Source.Text("path") + "/" + file.Text("path");
            var download = new Uri("https://raw.githubusercontent.com/" + string.Join('/', rawPath.Split('/').Select(Uri.EscapeDataString)));
            byte[]? bytes;
            if (file.Text("path") == ".rtl-upstream-license" && notice is not null) bytes = notice;
            else if (verifiedContent is null || !verifiedContent.TryGetValue(download.AbsoluteUri, out bytes))
                bytes = (await transport.GetAsync(download, SkillIntegrity.FileLimit(skill), null, null, ct).ConfigureAwait(false)).Bytes;
            SkillIntegrity.Require(bytes.LongLength == file.GetProperty("size").GetInt64() && SkillIntegrity.Hash(bytes) == file.Text("sha256"), "Downloaded skill file does not match the pinned manifest.");
            if (verifiedContent is not null) verifiedContent[download.AbsoluteUri] = bytes;
            var path = Child(staging, file.Text("path")); Directory.CreateDirectory(Path.GetDirectoryName(path)!); NoLinks(path);
            await File.WriteAllBytesAsync(path, bytes, ct).ConfigureAwait(false);
        }
        await VerifyAsync(record with { Destination = staging }, ct, validateDestination: false, progress).ConfigureAwait(false);
    }
    private string ValidateDestination(SkillInstallRecord record)
    {
        SkillIntegrity.Require(Guid.TryParseExact(record.InstallationId, "N", out _) && record.Environment == "Windows" &&
            (record.Scope == "User" && record.ProjectDirectory is null || record.Scope == "Project" && record.ProjectDirectory is not null), "Invalid installation ownership.");
        var targets = AllowedTargets(record.AgentId, record.ProjectDirectory);
        var destination = Path.GetFullPath(record.Destination);
        SkillIntegrity.Require(targets.Any(target => string.Equals(Path.GetDirectoryName(destination), Path.GetFullPath(target.Root), StringComparison.OrdinalIgnoreCase)), "Installation destination is outside its managed root.");
        SkillIntegrity.SafePath(Path.GetFileName(destination)); NoLinks(destination); return destination;
    }
    // Fast preview only; full byte integrity is still mandatory at install/remove.
    internal async Task InspectOwnershipAsync(SkillInstallRecord record, CancellationToken ct)
    {
        var destination = ValidateDestination(record); NoLinks(destination);
        var marker = Path.Combine(destination, ".rtl-terminal-managed"); NoLinks(marker);
        SkillIntegrity.Require(File.Exists(marker) && new FileInfo(marker).Length <= 128, "Managed ownership marker is missing or changed.");
        SkillIntegrity.Require(record.State == "Installed" && Directory.Exists(destination) &&
            await File.ReadAllTextAsync(marker, ct).ConfigureAwait(false) ==
            (record.OwnerId ?? record.InstallationId), "Managed ownership marker is missing or changed.");
    }
    internal async Task VerifyAsync(SkillInstallRecord record, CancellationToken ct, bool validateDestination = true, IProgress<string>? progress = null)
    {
        var destination = validateDestination ? ValidateDestination(record) : record.Destination; NoLinks(destination);
        SkillIntegrity.Require(Directory.Exists(destination) && await ReadOwnerAsync(destination, ct).ConfigureAwait(false) == (record.OwnerId ?? record.InstallationId), "Managed ownership marker is missing or changed.");
        var entries = record.Manifest.Array("manifest");
        SkillIntegrity.Require(entries.Length is > 0 and <= SkillIntegrity.MaxManifestEntries + 1, "Invalid installed file inventory.");
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".rtl-terminal-managed" };
        var feedback = System.Diagnostics.Stopwatch.StartNew(); var checkedFiles = 0;
        foreach (var file in entries)
        {
            ct.ThrowIfCancellationRequested(); var relative = SkillIntegrity.SafePath(file.Text("path"));
            SkillIntegrity.Require(expected.Add(relative) && file.Text("type") == "file", "Invalid installed file inventory.");
            var path = Child(destination, relative); NoLinks(path);
            SkillIntegrity.Require(File.Exists(path) && new FileInfo(path).Length == file.GetProperty("size").GetInt64() && new FileInfo(path).Length <= SkillIntegrity.MaxFileBytes &&
                SkillIntegrity.Hash(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false)) == file.Text("sha256"), "Local skill content changed. Removal is blocked to protect your edits.");
            checkedFiles++;
            if (feedback.ElapsedMilliseconds >= 200 || checkedFiles == entries.Length)
            { progress?.Report(UiText.Get("Verifying integrity") + $" · {checkedFiles} / {entries.Length} · " + relative); feedback.Restart(); }
        }
        foreach (var path in EnumerateSafe(destination))
            if (!Directory.Exists(path)) SkillIntegrity.Require(expected.Remove(Path.GetRelativePath(destination, path).Replace('\\', '/')), "Additional local files were found. Removal is blocked.");
        SkillIntegrity.Require(expected.Count == 0, "Installed file set is incomplete.");
    }
    internal async Task RemoveAsync(SkillInstallRecord selected, CancellationToken ct)
    {
        await mutations.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var owned = LockInventory(); var records = await ReadRecoveringAsync(ct).ConfigureAwait(false);
            var record = records.SingleOrDefault(r => r.InstallationId == selected.InstallationId) ?? throw new InvalidDataException("Managed record no longer exists.");
            var destination = ValidateDestination(record); await VerifyAsync(record, ct).ConfigureAwait(false);
            if (records.Any(r => r.InstallationId != record.InstallationId && string.Equals(r.Destination, destination, StringComparison.OrdinalIgnoreCase)))
            {
                await SaveAsync(records.Where(r => r.InstallationId != record.InstallationId), ct).ConfigureAwait(false);
                return;
            }
            var root = Path.GetDirectoryName(destination)!; var quarantine = Path.Combine(root, ".rtl-remove-" + record.InstallationId);
            SkillIntegrity.Require(!Directory.Exists(quarantine), "A previous removal requires manual review.");
            ct.ThrowIfCancellationRequested(); Directory.Move(destination, quarantine);
            try
            {
                await VerifyAsync(record with { Destination = quarantine }, CancellationToken.None, false).ConfigureAwait(false);
                await SaveAsync(records.Select(r => r.InstallationId == record.InstallationId ? r with { State = "Removing" } : r), CancellationToken.None).ConfigureAwait(false);
            }
            catch { Directory.Move(quarantine, destination); throw; }
            DeleteTree(quarantine, root);
            await PruneUpdateBackupAsync(record).ConfigureAwait(false);
            await SaveAsync(records.Where(r => r.InstallationId != record.InstallationId), CancellationToken.None).ConfigureAwait(false);
        }
        finally { mutations.Release(); }
    }
    internal static string RevisionState(SkillInstallRecord record, SkillCatalog catalog)
    {
        var entry = catalog.Skills.FirstOrDefault(s => s.Id == record.SkillId && s.SourceIdentity == record.SourceIdentity);
        return entry is null ? "Catalog entry unavailable" : entry.ContentId == record.ContentId && entry.Revision == record.Revision ? "Current catalog revision" : "Revision changed — review required";
    }
    internal static string Child(string root, string relative)
    {
        SkillIntegrity.SafePath(relative); var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        SkillIntegrity.Require(path.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Path escaped its root."); return path;
    }
    internal static void NoLinks(string path)
    {
        for (var item = Path.GetFullPath(path); !string.IsNullOrEmpty(item); item = Path.GetDirectoryName(item))
            try { SkillIntegrity.Require((File.GetAttributes(item) & FileAttributes.ReparsePoint) == 0, "Linked installation paths are not supported."); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
    }
    private static IEnumerable<string> EnumerateSafe(string root)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        { NoLinks(path); yield return path; if (Directory.Exists(path)) foreach (var child in EnumerateSafe(path)) yield return child; }
    }
    private static void DeleteTree(string path, string parent)
    {
        SkillIntegrity.Require(string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(parent), StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(path).StartsWith(".rtl-", StringComparison.Ordinal), "Cleanup escaped its staging root.");
        NoLinks(path); _ = EnumerateSafe(path).ToArray(); Directory.Delete(path, true);
    }
}
