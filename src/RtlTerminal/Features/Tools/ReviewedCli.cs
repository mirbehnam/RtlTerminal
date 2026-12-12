using System.IO;
using System.Text.Json;

namespace RtlTerminal.Tools;

// A catalog can reference these exact releases. It cannot supply npm arguments.
// Detection is deliberately passive: even --version can execute CLI bootstrap code.
internal sealed record ReviewedCli(string ToolId, string Revision, string Version, string Package, string EntryPoint, string MinimumNode)
{
    private static readonly ReviewedCli[] releases =
    [
        new("hyperframes", "f2aa3c60e2860f37228a0c7b0405189e52304f60", "0.10.26", "hyperframes", "bin/hyperframes.mjs", "22.19.0"),
        new("hyperframes", "18d67e145a3e8f28a039adb074d2030055fda88a", "0.10.36", "hyperframes", "bin/hyperframes.mjs", "22.19.0"),
        new("playwright-cli", "9d4d8e9a9070b2cb3438e64477b2f2674f52bce0", "0.1.26", "@playwright/cli", "playwright-cli.js", "20.0.0"),
        new("agent-browser", "95bad4a1944efb5f38824f9a81ab0b4c27825be6", "0.45.0", "agent-browser", "bin/agent-browser.js", "22.0.0")
    ];

    internal static ReviewedCli? Match(string tool, string revision, string version) =>
        releases.FirstOrDefault(x => x.ToolId == tool && x.Revision == revision && x.Version == version);

    internal void Validate(ToolDefinition tool)
    {
        if (tool.Id != ToolId || !releases.Contains(this)) throw new InvalidDataException("Unreviewed CLI release.");
    }

    internal string[] Arguments => ["install", "--global", "--ignore-scripts", "--no-audit", "--no-fund",
        "--registry=https://registry.npmjs.org/", Package + "@" + Version];

    internal async Task<string?> InstalledVersionAsync(string? executable, CancellationToken ct)
    {
        if (executable is null || !File.Exists(executable) || !executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetFileNameWithoutExtension(executable), ToolId, StringComparison.OrdinalIgnoreCase)) return null;
        var directory = Path.Combine(Path.GetDirectoryName(executable)!, "node_modules", Package);
        RtlTerminal.Downloads.DownloadIntegrity.NoLinks(directory);
        var file = new FileInfo(Path.Combine(directory, "package.json"));
        if (!file.Exists || file.Length > 262144 || !File.Exists(Path.Combine(directory, EntryPoint))) return null;
        await using var stream = file.OpenRead();
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;
        if (ToolId == "agent-browser" && !File.Exists(Path.Combine(directory, "node_modules", "@agent-browser", "cli-win32-x64-msvc", "bin", "agent-browser.exe")) &&
            !File.Exists(Path.Combine(Path.GetDirectoryName(directory)!, "@agent-browser", "cli-win32-x64-msvc", "bin", "agent-browser.exe")))
            return null;
        return root.GetProperty("name").GetString() == Package &&
            root.GetProperty("bin").GetProperty(ToolId).GetString() is { } bin &&
            (bin == EntryPoint || bin == "./" + EntryPoint) ? root.GetProperty("version").GetString() : null;
    }
}
