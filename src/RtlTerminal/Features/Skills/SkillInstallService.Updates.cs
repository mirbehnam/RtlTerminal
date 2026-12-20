using System.IO;
using System.Text.Json;

namespace RtlTerminal.Skills;

internal sealed partial class SkillInstallService
{
    private sealed record UpdateJournal(string Id, SkillInstallRecord[] Before, SkillInstallRecord[] After, bool ReplaceFiles);
    private const string UpdateConflict = "Skill update requires review. Existing files have been preserved.";
    private const string StalePlan = "The skill update plan changed. Check for updates and review it again.";
    private string JournalPath => recordsPath + ".update.json";

    private static async Task<string> ReadOwnerAsync(string directory, CancellationToken ct)
    {
        var marker = Path.Combine(directory, ".rtl-terminal-managed");
        NoLinks(marker);
        SkillIntegrity.Require(File.Exists(marker) && new FileInfo(marker).Length <= 128, UpdateConflict);
        return await File.ReadAllTextAsync(marker, ct).ConfigureAwait(false);
    }

    internal async Task RecoverUpdatesAsync(CancellationToken ct)
    {
        if (!File.Exists(JournalPath)) return;
        await mutations.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var lease = LockInventory();
            await ReadRecoveringAsync(ct).ConfigureAwait(false);
        }
        finally { mutations.Release(); }
    }

    // Browsing compares catalog metadata only; ApplyUpdateAsync always verifies full disk bytes.
    internal async Task<SkillUpdatePlan[]> PlanUpdatesAsync(SkillInstallRecord[] records, SkillCatalog? catalog, CancellationToken ct, bool verifyDisk = true)
    {
        var entries = catalog?.Skills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var plans = new List<SkillUpdatePlan>();
        foreach (var group in records.GroupBy(SkillUpdatePlan.DestinationKey, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            var owners = group.ToArray();
            var first = owners[0];
            var disk = SkillDiskState.Unverified;
            SkillInstallRecord? previous = null;
            try
            {
                var destination = ValidateOwners(owners);
                if (!Directory.Exists(destination)) disk = File.Exists(destination) ? SkillDiskState.Modified : SkillDiskState.Missing;
                else
                {
                    if (verifyDisk) await VerifyAsync(first, ct).ConfigureAwait(false);
                    disk = verifyDisk ? SkillDiskState.Verified : SkillDiskState.Unverified;
                }
                if ((disk == SkillDiskState.Verified || !verifyDisk && disk == SkillDiskState.Unverified) && first.UpdateBackupId is not null)
                {
                    try { previous = (await ReadPreviousAsync(owners, ct, verifyDisk).ConfigureAwait(false)).Before[0]; }
                    catch (Exception ex) when (UpdateFailure(ex)) { }
                }
            }
            catch (InvalidDataException) { disk = SkillDiskState.Modified; }
            catch (Exception ex) when (UpdateFailure(ex)) { }
            var entry = entries?.GetValueOrDefault(first.SkillId);
            var state = SkillUpdatePlan.Evaluate(first, entry, !verifyDisk && disk == SkillDiskState.Unverified ? SkillDiskState.Verified : disk);
            if (state is SkillUpdateState.Available or SkillUpdateState.MetadataOnly && !MatchesTarget(owners, entry!))
                state = SkillUpdateState.Unresolved;
            plans.Add(new(owners, state, disk, entry, catalog?.Bundle.Commit, catalog?.ContentId, previous));
        }
        return plans.ToArray();
    }

    internal async Task ApplyUpdateAsync(SkillUpdatePlan plan, SkillCatalogService catalog, bool rollback, CancellationToken ct,
        IProgress<string>? progress = null, Action<string>? checkpoint = null)
    {
        await mutations.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var lease = LockInventory();
            var records = await ReadRecoveringAsync(ct).ConfigureAwait(false);
            var destination = ValidateOwners(plan.Owners);
            var owners = records.Where(r => SamePath(SkillUpdatePlan.DestinationKey(r), destination)).ToArray();
            SkillIntegrity.Require(SameRecords(owners, plan.Owners), StalePlan);
            var first = owners[0];
            await VerifyAsync(first, ct).ConfigureAwait(false);
            var id = Guid.NewGuid().ToString("N");
            var folder = UpdateFolder(destination, id);
            var stage = Path.Combine(folder, "new");
            var backup = Path.Combine(folder, "previous");
            var didCommit = false;
            var ownsFolder = false;
            UpdateJournal? journal = null;
            try
            {
                NoLinks(folder);
                SkillIntegrity.Require(!Exists(folder), UpdateConflict);
                Directory.CreateDirectory(folder);
                ownsFolder = true;
                SkillInstallRecord[] next;
                bool replace;
                if (rollback)
                {
                    var saved = await ReadPreviousAsync(owners, ct).ConfigureAwait(false);
                    SkillIntegrity.Require(plan.Previous is not null && SameRecords([plan.Previous], [saved.Before[0]]), StalePlan);
                    // Owners added since publication share the same verified tree.
                    next = owners.Select(r => NewRevision(r, saved.Before[0], id)).ToArray();
                    replace = saved.ReplaceFiles;
                    await CopyVerifiedTreeAsync(saved.Before[0], Path.Combine(UpdateFolder(destination, saved.Id), "previous"),
                        stage, ct).ConfigureAwait(false);
                }
                else
                {
                    var snapshot = catalog.Memory;
                    var entry = CurrentTarget(plan, owners, snapshot);
                    var (manifest, notice, content) = await PreparePayloadAsync(entry, null, ct).ConfigureAwait(false);
                    next = owners.Select(r => r with { Revision = entry.Revision, ContentId = entry.ContentId, Manifest = manifest,
                        CatalogVersion = snapshot!.Version, Review = SkillReview.From(entry), UpdateBackupId = id }).ToArray();
                    replace = plan.State == SkillUpdateState.Available;
                    SkillIntegrity.Require(replace || SameFiles(first, next[0]), UpdateConflict);
                    await WritePayloadAsync(entry, next[0], stage, notice, content, ct, progress).ConfigureAwait(false);
                }
                if (rollback) await VerifyAsync(next[0] with { Destination = stage }, ct, false).ConfigureAwait(false);
                foreach (var path in EnumerateSafe(stage).Where(File.Exists))
                {
                    ct.ThrowIfCancellationRequested();
                    using var stagedFile = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                    stagedFile.Flush(true);
                }
                using var catalogLease = rollback ? null : await catalog.LockUpdatePublicationAsync(ct).ConfigureAwait(false);
                await VerifyAsync(first, ct).ConfigureAwait(false);
                if (!rollback) CurrentTarget(plan, owners, catalog.Memory);
                var intent = new UpdateJournal(id, owners, next, replace);
                await WriteUpdateJsonAsync(Path.Combine(folder, "revision.json"), intent, ct).ConfigureAwait(false);
                await WriteUpdateJsonAsync(JournalPath, intent, ct).ConfigureAwait(false);
                journal = intent;
                checkpoint?.Invoke("journal");
                ct.ThrowIfCancellationRequested();
                NoLinks(folder);
                NoLinks(destination);
                if (replace)
                {
                    Directory.Move(destination, backup);
                    checkpoint?.Invoke("backup");
                    await VerifyAsync(first with { Destination = backup }, ct, false).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    Directory.Move(stage, destination);
                }
                else Directory.Move(stage, backup);
                checkpoint?.Invoke("publish");
                await VerifyAsync(next[0], ct).ConfigureAwait(false);
                await VerifyAsync(first with { Destination = backup }, ct, false).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                var replacements = next.ToDictionary(r => r.InstallationId);
                checkpoint?.Invoke("inventory");
                await SaveAsync(records.Select(r => replacements.GetValueOrDefault(r.InstallationId, r)), CancellationToken.None).ConfigureAwait(false);
                didCommit = true;
                checkpoint?.Invoke("committed");
                await PruneUpdateBackupAsync(first).ConfigureAwait(false);
                File.Delete(JournalPath);
            }
            catch (Exception ex) when (ex is not SimulatedSkillUpdateCrash)
            {
                if (didCommit)
                {
                    System.Diagnostics.Trace.TraceWarning("Skill update committed; cleanup deferred: {0}", ex.GetType().Name);
                    return;
                }
                if (journal is not null) await RecoverJournalAsync(journal, records, CancellationToken.None).ConfigureAwait(false);
                else if (ownsFolder && Directory.Exists(folder)) DeleteTree(folder, Path.GetDirectoryName(folder)!);
                throw;
            }
        }
        finally { mutations.Release(); }
    }

    // Recovery uses the atomically replaced inventory as the commit decision.
    // Verify every surviving tree before moving or deleting any of them.
    private async Task<SkillInstallRecord[]> ReadRecoveringAsync(CancellationToken ct)
    {
        var records = await ReadAsync(ct).ConfigureAwait(false);
        if (File.Exists(JournalPath))
            await RecoverJournalAsync(await ReadUpdateJsonAsync(JournalPath, ct).ConfigureAwait(false), records, ct).ConfigureAwait(false);
        return records;
    }

    private async Task RecoverJournalAsync(UpdateJournal journal, SkillInstallRecord[] records, CancellationToken ct)
    {
        var destination = ValidateJournal(journal);
        var folder = UpdateFolder(destination, journal.Id);
        var stage = Path.Combine(folder, "new");
        var backup = Path.Combine(folder, "previous");
        var current = records.Where(r => SamePath(SkillUpdatePlan.DestinationKey(r), destination)).ToArray();
        var committed = SameRecords(current, journal.After);
        SkillIntegrity.Require(committed || SameRecords(current, journal.Before), UpdateConflict);
        var old = journal.Before[0];
        var next = journal.After[0];
        NoLinks(folder);
        NoLinks(stage);
        NoLinks(backup);
        SkillIntegrity.Require(Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder)
            .All(p => p == stage || p == backup || p == Path.Combine(folder, "revision.json")), UpdateConflict);
        var descriptor = await ReadUpdateJsonAsync(Path.Combine(folder, "revision.json"), ct).ConfigureAwait(false);
        SkillIntegrity.Require(descriptor.Id == journal.Id && descriptor.ReplaceFiles == journal.ReplaceFiles &&
            SameRecords(descriptor.Before, journal.Before) && SameRecords(descriptor.After, journal.After), UpdateConflict);
        var hasStage = Directory.Exists(stage);
        var hasBackup = Directory.Exists(backup);
        var hasLive = Directory.Exists(destination);
        SkillIntegrity.Require(!File.Exists(stage) && !File.Exists(backup) && !File.Exists(destination), UpdateConflict);
        if (hasStage) await VerifyAsync(next with { Destination = stage }, ct, false).ConfigureAwait(false);
        if (hasBackup) await VerifyAsync(old with { Destination = backup }, ct, false).ConfigureAwait(false);
        if (committed)
        {
            SkillIntegrity.Require(hasBackup && !hasStage && hasLive, UpdateConflict);
            await VerifyAsync(next, ct).ConfigureAwait(false);
            await PruneUpdateBackupAsync(old).ConfigureAwait(false);
            File.Delete(JournalPath);
            return;
        }
        if (journal.ReplaceFiles && hasBackup)
        {
            SkillIntegrity.Require(hasStage || hasLive, UpdateConflict);
            if (hasLive)
            {
                SkillIntegrity.Require(!hasStage, UpdateConflict);
                await VerifyAsync(next, ct).ConfigureAwait(false);
                Directory.Move(destination, stage);
            }
            Directory.Move(backup, destination);
        }
        else await VerifyAsync(old, ct).ConfigureAwait(false);
        // The current tree and inventory are now consistent even if cleanup fails.
        File.Delete(JournalPath);
        DeleteTree(folder, Path.GetDirectoryName(folder)!);
    }

    private async Task<UpdateJournal> ReadPreviousAsync(SkillInstallRecord[] owners, CancellationToken ct, bool verifyDisk = true)
    {
        var first = owners[0];
        var folder = UpdateFolder(first.Destination, first.UpdateBackupId ?? "");
        var previous = await ReadUpdateJsonAsync(Path.Combine(folder, "revision.json"), ct).ConfigureAwait(false);
        SkillIntegrity.Require(previous.Id == first.UpdateBackupId && SamePath(ValidateJournal(previous), first.Destination) &&
            SameTreeRevision(previous.After[0], first), UpdateConflict);
        if (verifyDisk) await VerifyAsync(previous.Before[0] with { Destination = Path.Combine(folder, "previous") }, ct, false).ConfigureAwait(false);
        return previous;
    }

    private async Task PruneUpdateBackupAsync(SkillInstallRecord record)
    {
        if (record.UpdateBackupId is null) return;
        try
        {
            var saved = await ReadPreviousAsync([record], CancellationToken.None).ConfigureAwait(false);
            var folder = UpdateFolder(record.Destination, saved.Id);
            SkillIntegrity.Require(Directory.EnumerateFileSystemEntries(folder).Count() == 2, UpdateConflict);
            DeleteTree(folder, Path.GetDirectoryName(folder)!);
        }
        catch (Exception ex) when (UpdateFailure(ex))
        { System.Diagnostics.Trace.TraceWarning("Previous skill backup retained for review: {0}", ex.GetType().Name); }
    }

    private async Task CopyVerifiedTreeAsync(SkillInstallRecord record, string source, string stage, CancellationToken ct)
    {
        Directory.CreateDirectory(stage);
        foreach (var file in record.Manifest.Array("manifest").Select(m => m.Text("path")).Append(".rtl-terminal-managed"))
        {
            ct.ThrowIfCancellationRequested();
            var input = Child(source, file);
            NoLinks(input);
            var path = Child(stage, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = File.OpenRead(input);
            SkillIntegrity.Require(from.Length <= SkillIntegrity.MaxFileBytes, UpdateConflict);
            using var to = new FileStream(path, FileMode.CreateNew);
            await from.CopyToAsync(to, ct).ConfigureAwait(false);
        }
    }

    private SkillEntry CurrentTarget(SkillUpdatePlan plan, SkillInstallRecord[] owners, SkillCatalog? catalog)
    {
        var entry = catalog?.Skills.FirstOrDefault(e => e.Id == plan.Installed.SkillId);
        SkillIntegrity.Require(plan.CanUpdate && catalog?.Bundle.Channel == SkillCatalogChannel.Current &&
            catalog.Bundle.Commit == plan.CatalogCommit && catalog.ContentId == plan.CatalogContent &&
            entry is not null && plan.Entry is not null && entry.Data.GetRawText() == plan.Entry.Data.GetRawText() &&
            SkillUpdatePlan.Evaluate(owners[0], entry, SkillDiskState.Verified) == plan.State && MatchesTarget(owners, entry), StalePlan);
        return entry!;
    }

    private static bool MatchesTarget(SkillInstallRecord[] owners, SkillEntry entry) =>
        owners.All(r => string.Equals(Path.GetFileName(r.Destination), entry.Name, StringComparison.Ordinal) &&
            (r.Review is null || r.Review.Repository == entry.Source.Text("repository") && r.Review.SourcePath == entry.Source.Text("path")) &&
            (r.AgentId == "shared" || entry.Compatibility(r.AgentId) != "incompatible"));

    private string ValidateOwners(SkillInstallRecord[] owners)
    {
        SkillIntegrity.Require(owners.Length > 0, UpdateConflict);
        var first = owners[0];
        var path = ValidateDestination(first);
        ValidateUpdateManifest(first);
        SkillIntegrity.Require(owners.All(r => r.State == "Installed" && SamePath(ValidateDestination(r), path) &&
            SameTreeRevision(r, first) && r.UpdateBackupId == first.UpdateBackupId), UpdateConflict);
        return path;
    }

    private static void ValidateUpdateManifest(SkillInstallRecord record)
    {
        var entries = record.Manifest.Array("manifest");
        var tree = entries.Where(file => file.Text("path") != ".rtl-upstream-license").ToArray();
        var cpp = record.SkillId == SkillIntegrity.CppSkillId;
        var fileLimit = cpp ? SkillIntegrity.CppFileLimit : SkillIntegrity.MaxFileBytes;
        SkillIntegrity.Require(entries.Length - tree.Length <= 1 && tree.Length is > 0 and <= SkillIntegrity.MaxManifestEntries &&
            tree.Length == record.Manifest.GetProperty("fileCount").GetInt32() && SkillIntegrity.Commit(record.Revision) &&
            entries.All(file => ValidFileSize(file, fileLimit)) &&
            tree.Sum(file => file.GetProperty("size").GetInt64()) == record.Manifest.GetProperty("totalBytes").GetInt64() &&
            entries.Sum(file => file.GetProperty("size").GetInt64()) <= (cpp ? SkillIntegrity.CppTotalLimit : SkillIntegrity.DefaultTotalLimit + fileLimit) &&
            SkillIntegrity.TreeHash(tree) == record.ContentId, UpdateConflict);
        if (record.Review is { } review)
        {
            var notice = entries.SingleOrDefault(file => file.Text("path") == ".rtl-upstream-license");
            SkillIntegrity.Require(review.ExternalLicense
                ? notice.Text("sha256") == review.License.Text("evidenceHash") && notice.ValueKind == JsonValueKind.Object
                : notice.ValueKind == JsonValueKind.Undefined, UpdateConflict);
        }
    }

    private static bool ValidFileSize(JsonElement file, int fileLimit)
    {
        var size = file.GetProperty("size").GetInt64();
        return size >= 0 && size <= fileLimit;
    }

    private string ValidateJournal(UpdateJournal journal)
    {
        var destination = ValidateOwners(journal.Before);
        SkillIntegrity.Require(Guid.TryParseExact(journal.Id, "N", out _) &&
            SamePath(ValidateOwners(journal.After), destination) &&
            journal.After.All(r => r.UpdateBackupId == journal.Id) &&
            SameRecords(journal.Before.Select(r => NewRevision(r, journal.After[0], journal.Id)), journal.After) &&
            (journal.ReplaceFiles || SameFiles(journal.Before[0], journal.After[0])), UpdateConflict);
        return destination;
    }

    private static SkillInstallRecord NewRevision(SkillInstallRecord owner, SkillInstallRecord revision, string id) =>
        owner with { Revision = revision.Revision, ContentId = revision.ContentId, Manifest = revision.Manifest,
            CatalogVersion = revision.CatalogVersion, Review = revision.Review, UpdateBackupId = id };
    private static bool SameTreeRevision(SkillInstallRecord a, SkillInstallRecord b) =>
        (a.OwnerId ?? a.InstallationId) == (b.OwnerId ?? b.InstallationId) &&
        a.SkillId == b.SkillId && a.SourceIdentity == b.SourceIdentity && a.Revision == b.Revision &&
        a.ContentId == b.ContentId && a.Manifest.GetRawText() == b.Manifest.GetRawText();
    private static bool SameFiles(SkillInstallRecord a, SkillInstallRecord b) =>
        SkillUpdatePlan.Files(a.Manifest, null).OrderBy(p => p.Key, StringComparer.Ordinal)
            .SequenceEqual(SkillUpdatePlan.Files(b.Manifest, null).OrderBy(p => p.Key, StringComparer.Ordinal));
    private static bool SameRecords(IEnumerable<SkillInstallRecord> a, IEnumerable<SkillInstallRecord> b) =>
        JsonSerializer.Serialize(a.OrderBy(r => r.InstallationId, StringComparer.Ordinal), SkillJson.Options) ==
        JsonSerializer.Serialize(b.OrderBy(r => r.InstallationId, StringComparer.Ordinal), SkillJson.Options);
    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
    private static string UpdateFolder(string destination, string id)
    {
        SkillIntegrity.Require(Guid.TryParseExact(id, "N", out _), UpdateConflict);
        // Keep temporary and retained SKILL.md files outside the discovery root.
        var skillsRoot = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        return Path.Combine(Path.GetDirectoryName(skillsRoot)!, ".rtl-update-" + id);
    }
    private const int MaxUpdateJournalBytes = 34 * 1024 * 1024;
    private static Task WriteUpdateJsonAsync(string path, UpdateJournal journal, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(journal, SkillJson.Options);
        SkillIntegrity.Require(bytes.Length <= MaxUpdateJournalBytes, UpdateConflict);
        return SkillStorage.AtomicWriteAsync(path, bytes, ct);
    }
    private static async Task<UpdateJournal> ReadUpdateJsonAsync(string path, CancellationToken ct)
    {
        NoLinks(path);
        SkillIntegrity.Require(File.Exists(path) && new FileInfo(path).Length <= MaxUpdateJournalBytes, UpdateConflict);
        return JsonSerializer.Deserialize<UpdateJournal>(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false), SkillJson.Options)
            ?? throw new InvalidDataException(UpdateConflict);
    }
    private static bool UpdateFailure(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException
        or ArgumentException or NotSupportedException or InvalidOperationException or KeyNotFoundException;
}

// Used by the regression tests to leave the durable state exactly as a process exit would.
internal sealed class SimulatedSkillUpdateCrash : Exception;
