using System.IO;
using System.Text.Json;

namespace RtlTerminal.Skills;

// Disposable presentation cache only. Never used to authorize install/removal or
// replace the managed inventory, and never touched before the library is opened.
internal sealed class SkillPackStatusCache(string path)
{
    private static readonly SemaphoreSlim io = new(1, 1);
    private Dictionary<string, DateTimeOffset> memory = [];
    internal bool Installed(string key) => memory.ContainsKey(key);
    private static string Group(string key) => key.Split('.')[0];
    internal bool HasGroup(string key) => memory.Keys.Any(k => Group(k) == Group(key));
    internal async Task LoadAsync(CancellationToken ct)
    {
        await io.WaitAsync(ct).ConfigureAwait(false);
        try { memory = await ReadAsync(ct).ConfigureAwait(false); }
        finally { io.Release(); }
    }
    private async Task<Dictionary<string, DateTimeOffset>> ReadAsync(CancellationToken ct)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 128 * 1024) return [];
            var data = JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false), SkillJson.Options);
            if (data is null || data.Count > 256 || data.Keys.Any(k => !System.Text.RegularExpressions.Regex.IsMatch(k, "^sha256:[a-f0-9]{64}(?:\\.[a-f0-9]{64})?$"))) return [];
            return data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { System.Diagnostics.Trace.TraceWarning("Pack status cache read: {0}", ex.GetType().Name); return []; }
    }
    internal async Task<bool> SetAsync(string key, bool installed, CancellationToken ct)
    {
        await io.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var changed = memory.ContainsKey(key) != installed || !installed && HasGroup(key);
            var latest = await ReadAsync(ct).ConfigureAwait(false);
            foreach (var old in latest.Keys.Where(k => Group(k) == Group(key) && k != key).ToArray()) latest.Remove(old);
            if (installed) latest[key] = DateTimeOffset.UtcNow; else latest.Remove(key);
            while (latest.Count > 256) latest.Remove(latest.MinBy(p => p.Value).Key);
            memory = latest;
            await SkillStorage.AtomicWriteAsync(path, JsonSerializer.SerializeToUtf8Bytes(latest, SkillJson.Options), ct).ConfigureAwait(false);
            return changed;
        }
        finally { io.Release(); }
    }
}
