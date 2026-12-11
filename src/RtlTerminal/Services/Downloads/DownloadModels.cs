using System.Net;
using System.Net.Http;
using System.IO;

namespace RtlTerminal.Downloads;

internal enum DownloadErrorKind { InvalidSource, Http, RateLimit, Timeout, Size, Integrity, Storage, Conflict }
internal sealed class DownloadException(DownloadErrorKind kind, string message, Exception? inner = null) : IOException(message, inner)
{
    internal DownloadErrorKind Kind { get; } = kind;
}
internal sealed record DownloadPolicy(string Id, string[] Hosts, int Redirects = 0, bool AllowLoopbackHttp = false)
{
    internal TimeSpan HeaderTimeout { get; init; } = TimeSpan.FromSeconds(20);
    internal TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(30);
    internal TimeSpan Deadline { get; init; } = TimeSpan.FromMinutes(10);
    internal int Retries { get; init; } = 1;
    internal void Validate(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.UserInfo != "" || uri.Fragment != "" || !uri.IsDefaultPort && !(AllowLoopbackHttp && uri.IsLoopback) ||
            !(uri.Scheme == "https" || AllowLoopbackHttp && uri.IsLoopback && uri.Scheme == "http") ||
            !Hosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase))
            throw new DownloadException(DownloadErrorKind.InvalidSource, "Unsupported download origin.");
        if (Redirects is < 0 or > 5 || Retries is < 0 or > 3 || HeaderTimeout <= TimeSpan.Zero || ReadTimeout <= TimeSpan.Zero || Deadline <= TimeSpan.Zero)
            throw new DownloadException(DownloadErrorKind.InvalidSource, "Invalid download policy.");
    }
}
internal sealed record DownloadRequest(Uri Source, DownloadPolicy Policy, long MaximumBytes, long? ExpectedSize = null,
    string? Sha256 = null, string? ETag = null, string? LastModified = null)
{
    internal string? Accept { get; init; }
    internal string UserAgent { get; init; } = "RtlTerminal/1.0";
    internal void Validate()
    {
        Policy.Validate(Source);
        if (MaximumBytes is <= 0 or > 8L * 1024 * 1024 * 1024 || ExpectedSize is < 0 || ExpectedSize > MaximumBytes ||
            Sha256 is not null && !System.Text.RegularExpressions.Regex.IsMatch(Sha256, "^[a-fA-F0-9]{64}$"))
            throw new DownloadException(DownloadErrorKind.Size, "Invalid size or SHA-256 contract.");
    }
}
internal sealed record DownloadBytes(byte[] Bytes, string? ETag, string? LastModified, bool NotModified = false);
internal sealed record DownloadProgress(string Stage, long Bytes, long? Total, double BytesPerSecond, double AverageBytesPerSecond)
{
    internal double? Percentage => Total > 0 ? Math.Min(100, 100.0 * Bytes / Total.Value) : null;
    internal TimeSpan? Remaining => Total is { } total && BytesPerSecond > 0 ? TimeSpan.FromSeconds(Math.Max(0, total - Bytes) / BytesPerSecond) : null;
}
internal sealed record DownloadArtifact(string Path, long Size, string Sha256, bool PublishedHashVerified, bool FromCache) : IDisposable
{
    internal IDisposable? Lease { get; init; }
    public void Dispose() => Lease?.Dispose();
}
internal sealed record ArtifactCachePolicy(long MaximumBytes, TimeSpan Retention, TimeSpan PartialRetention)
{
    internal static ArtifactCachePolicy Default => new(1024L * 1024 * 1024, TimeSpan.FromDays(7), TimeSpan.FromDays(1));
}
