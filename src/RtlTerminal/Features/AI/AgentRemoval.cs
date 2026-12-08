using System.IO;
using System.Security.Cryptography;

namespace RtlTerminal.AI;

// Native removal deliberately removes only the verified launcher. Agent-owned
// uninstallers can also erase credentials, conversations and shared configuration.
internal static class AgentRemoval
{
    internal static string? NativePath(string id) => id switch
    {
        "claude" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe"),
        "mimo" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mimocode", "bin", "mimo.exe"),
        "opencode" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".opencode", "bin", "opencode.exe"),
        "antigravity" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe"),
        _ => null
    };

    internal static bool Supports(AgentDefinition definition, AgentInstallation? installation) =>
        installation is { Method: "Native", Runnable: true } && NativePath(definition.Id) is { } expected &&
        string.Equals(Path.GetFullPath(installation.Path), expected, StringComparison.OrdinalIgnoreCase);

    internal static CommandPlan Plan(AgentDefinition definition, AgentInstallation selected, string workingDirectory)
    {
        if (!Supports(definition, selected)) throw new NotSupportedException("No verified native removal target exists for this installation.");
        var script = Script(selected.Path);
        return new(Guid.NewGuid(), AgentProcesses.PowerShell, ["-NoProfile", "-Command", script], workingDirectory,
            "Windows", "Uninstalling: " + definition.Name, "Native: remove selected executable only; preserve settings, credentials, conversations and cached versions");
    }

    internal static string Script(string executable)
    {
        var full = Path.GetFullPath(executable);
        for (FileSystemInfo? entry = new FileInfo(full); entry is not null; entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent)
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new NotSupportedException("Native removal through a symbolic link or junction is not supported. Use the original installer.");
        using var stream = File.OpenRead(full);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        // Revalidate both identity and link ancestry inside the real command tab.
        // No recursive deletion and no deletion of shared PATH/configuration.
        return "$ErrorActionPreference='Stop'; try { $p=" + CommandPlan.Quote(full) +
            "; $entry=Get-Item -LiteralPath $p -Force; while ($null -ne $entry) { if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Removal target contains a link or junction' }; if ($entry -is [IO.FileInfo]) {$entry=$entry.Directory} else {$entry=$entry.Parent} }; " +
            "$sha=[Security.Cryptography.SHA256]::Create(); $stream=[IO.File]::OpenRead($p); try {$actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')} finally {$stream.Dispose(); $sha.Dispose()}; if ($actual -ne " + CommandPlan.Quote(hash) +
            ") { throw 'Executable changed after confirmation. Refresh and retry.' }; Remove-Item -LiteralPath $p -Force; " +
            "if (Test-Path -LiteralPath $p) { throw 'Executable still exists' }; Write-Output 'Selected executable removed. Settings and conversation data were preserved.'; exit 0 } catch { Write-Error $_; exit 1 }";
    }

    internal static bool Verified(AgentInstallation? selected, AgentSnapshot snapshot) => selected is not null &&
        !File.Exists(selected.Path) && !snapshot.Installations.Any(i => string.Equals(i.Path, selected.Path, StringComparison.OrdinalIgnoreCase)) &&
        snapshot.State != AgentState.Unknown;
}
