using System.IO;
using System.IO.Compression;
using System.Text.Json;
using RtlTerminal.Downloads;

namespace RtlTerminal.Tools;

internal static class PortableToolArchive
{
    internal static async Task InstallAsync(string archive, string destination, string[] executables, CancellationToken ct,
        string? browserFolder = null, Func<string, CancellationToken, Task>? verify = null)
    {
        DownloadIntegrity.NoLinks(destination);
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Existing tool files cannot be overwritten.");
        var parent = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            if (zip.Entries.Count is 0 or > 10000) throw new InvalidDataException("Invalid archive entry count.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                var path = entry.FullName.Replace('\\', '/');
                var pieces = path.TrimEnd('/').Split('/');
                if (path.Length > 240 || pieces.Any(p => p.Length == 0 || p is "." or ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    p.EndsWith('.') || p.EndsWith(' ') || System.Text.RegularExpressions.Regex.IsMatch(p, "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ||
                    (entry.ExternalAttributes >> 16 & 0xF000) is 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                    !seen.Add(path.TrimEnd('/')))
                    throw new InvalidDataException("Unsafe archive path, link or case-insensitive collision.");
                total = checked(total + entry.Length);
                if (entry.Length > 256L * 1024 * 1024 || total > 768L * 1024 * 1024) throw new InvalidDataException("Archive exceeds extraction limits.");
                var target = Path.GetFullPath(Path.Combine(stage, path));
                if (!target.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Archive path escaped staging.");
                if (path.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var input = entry.Open();
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                var buffer = new byte[65536]; long written = 0;
                while (true)
                {
                    var count = await input.ReadAsync(buffer, ct).ConfigureAwait(false); if (count == 0) break;
                    written += count; if (written > entry.Length) throw new InvalidDataException("Archive entry exceeds its declared size.");
                    await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                }
                if (written != entry.Length) throw new InvalidDataException("Truncated archive entry.");
            }
            var candidateDirectories = browserFolder is null
                ? Directory.EnumerateDirectories(stage, "bin", SearchOption.AllDirectories)
                : new[] { Path.Combine(stage, browserFolder) };
            var bins = candidateDirectories
                .Where(bin => executables.All(exe => File.Exists(Path.Combine(bin, exe)))).ToArray();
            if (bins.Length != 1) throw new InvalidDataException("Required package executables were not found in one unambiguous bin directory.");
            var packageRoot = Path.GetDirectoryName(bins[0])!;
            if (packageRoot == stage) throw new InvalidDataException("Expected a single distribution directory.");
            if (browserFolder is null)
                await File.WriteAllBytesAsync(Path.Combine(packageRoot, "rtl-managed-tool.json"), JsonSerializer.SerializeToUtf8Bytes(new
                { Package = "ffmpeg-distribution", InstalledAt = DateTimeOffset.UtcNow, Components = executables }), ct).ConfigureAwait(false);
            else packageRoot = bins[0];
            if (verify is not null) await verify(packageRoot, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            DownloadIntegrity.NoLinks(destination);
            Directory.Move(packageRoot, destination);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }
}
