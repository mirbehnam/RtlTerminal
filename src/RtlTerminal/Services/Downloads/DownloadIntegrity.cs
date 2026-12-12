using System.IO;
using System.Security.Cryptography;

namespace RtlTerminal.Downloads;

internal static class DownloadIntegrity
{
    internal static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false));
    }
    internal static async Task<bool> MatchesAsync(string path, long size, string sha256, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return file.Length == size && Convert.ToHexString(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
    internal static void NoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((Directory.Exists(current) || File.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new DownloadException(DownloadErrorKind.Storage, "Storage through links or junctions is not supported.");
    }
    internal static void DeleteIfExists(string path)
    {
        try { NoLinks(path); if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("Download cleanup: {0}", ex.GetType().Name); }
    }
}
