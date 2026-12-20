using System.IO;
using System.Text.Json;

namespace RtlTerminal.Skills;

internal enum SkillUpdateState { Current, Available, MetadataOnly, Blocked, Unresolved, LocalConflict }
internal enum SkillDiskState { Verified, Modified, Missing, Unverified }

internal sealed record SkillReview(JsonElement License, JsonElement Profile, JsonElement Dependencies, bool ExternalLicense,
    string Repository, string SourcePath)
{
    internal static SkillReview From(SkillEntry entry) => new(entry.Data.GetProperty("license"),
        entry.Data.TryGetProperty("localMode", out var profile) ? profile : JsonSerializer.SerializeToElement<object?>(null),
        SkillLocalProfile.Requirements(entry), !entry.Data.GetProperty("license").Text("path")
            .StartsWith(entry.Source.Text("path") + "/", StringComparison.Ordinal),
        entry.Source.Text("repository"), entry.Source.Text("path"));
}

internal sealed record SkillUpdatePlan(SkillInstallRecord[] Owners, SkillUpdateState State, SkillDiskState Disk,
    SkillEntry? Entry, string? CatalogCommit, string? CatalogContent, SkillInstallRecord? Previous = null)
{
    internal SkillInstallRecord Installed => Owners[0];
    internal bool CanUpdate => State is SkillUpdateState.Available or SkillUpdateState.MetadataOnly;
    internal string Label => State switch
    {
        SkillUpdateState.Available => "Update available",
        SkillUpdateState.MetadataOnly => "Metadata-only update",
        SkillUpdateState.Blocked => "Update blocked by catalog review",
        SkillUpdateState.Unresolved => "Catalog entry unavailable or source changed",
        SkillUpdateState.LocalConflict => "Missing or modified destination",
        _ => "Current catalog revision"
    };

    internal static SkillUpdateState Evaluate(SkillInstallRecord record, SkillEntry? entry, SkillDiskState disk)
    {
        if (entry is null || entry.SourceIdentity != record.SourceIdentity) return SkillUpdateState.Unresolved;
        if (entry.Status != "active" || entry.LocalProfile is not { Reviewed: true } ||
            entry.Data.GetProperty("localMode").GetProperty("localOnly").ValueKind != JsonValueKind.True ||
            SkillInstallService.BlockReason(entry) is not null) return SkillUpdateState.Blocked;
        if (disk != SkillDiskState.Verified) return SkillUpdateState.LocalConflict;
        if (entry.ContentId != record.ContentId) return SkillUpdateState.Available;
        return entry.Revision != record.Revision ? SkillUpdateState.MetadataOnly : SkillUpdateState.Current;
    }

    internal static string DestinationKey(SkillInstallRecord record)
    {
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(record.Destination)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return record.Destination; }
    }

    internal static Dictionary<string, string> Files(JsonElement integrity, SkillReview? review)
    {
        var files = integrity.Array("manifest").ToDictionary(f => f.Text("path"),
            f => f.Text("sha256") + "/" + f.Text("mode"), StringComparer.Ordinal);
        if (review is { ExternalLicense: true } && review.License.Text("evidenceHash") is { Length: > 0 } hash)
            files.TryAdd(".rtl-upstream-license", hash + "/100644");
        return files;
    }
}
