using System.IO;
using System.Text.Json;

namespace RtlTerminal.AI;

/// <summary>Resolves known npm shims to their Node entry point without launching PowerShell.</summary>
internal static class NpmShimCommand
{
    internal static (string Node, string Entry)? Resolve(string shim)
    {
        if (!Path.GetExtension(shim).Equals(".cmd", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            if (!File.Exists(shim) || new FileInfo(shim).Length > 32768) return null;
            var text = File.ReadAllText(shim).Replace('\\', '/');
            var directory = Path.GetDirectoryName(shim)!;
            foreach (var package in new[] { "@openai/codex", "@anthropic-ai/claude-code", "@mimo-ai/cli", "@opencode/cli", "opencode-ai", "npm" })
            {
                if (!text.Contains("node_modules/" + package + "/", StringComparison.Ordinal)) continue;
                var root = Path.Combine(directory, "node_modules", package.Replace('/', Path.DirectorySeparatorChar));
                var manifest = Path.Combine(root, "package.json");
                if (!File.Exists(manifest) || new FileInfo(manifest).Length > 131072) continue;
                using var json = JsonDocument.Parse(File.ReadAllText(manifest));
                if (json.RootElement.GetProperty("name").GetString() != package || !json.RootElement.TryGetProperty("bin", out var bin)) continue;
                string? relative = bin.ValueKind == JsonValueKind.String ? bin.GetString() :
                    bin.ValueKind == JsonValueKind.Object && bin.TryGetProperty(Path.GetFileNameWithoutExtension(shim), out var entry) ? entry.GetString() : null;
                if (relative is null) continue;
                var full = Path.GetFullPath(Path.Combine(root, relative));
                if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    !new[] { ".js", ".cjs", ".mjs" }.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase) || !File.Exists(full)) continue;
                var node = new[] { Path.Combine(directory, "node.exe") }.Concat(AgentProcesses.Find("node"))
                    .FirstOrDefault(p => Path.GetExtension(p).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(p));
                if (node is not null) return (node, full);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or ArgumentException or InvalidOperationException)
        { System.Diagnostics.Trace.TraceWarning("npm shim resolution: {0}", ex.GetType().Name); }
        return null;
    }
}
