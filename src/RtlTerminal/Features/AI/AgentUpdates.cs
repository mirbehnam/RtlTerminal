using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.AI;

internal static class AgentUpdates
{
    internal static string? MetadataUrl(AgentDefinition definition, AgentInstallation? installation = null) =>
        definition.Id == "opencode" && installation?.Method == "npm" && installation.PackageId is "@opencode/cli" or "opencode-ai" ? "https://registry.npmjs.org/" + Uri.EscapeDataString(installation.PackageId) + "/latest" :
        installation?.Method == "Native" && definition.Id == "claude" ? "https://api.github.com/repos/anthropics/claude-code/releases/latest" :
        installation?.Method == "Native" && definition.Id == "mimo" ? "https://api.github.com/repos/XiaomiMiMo/MiMo-Code/releases/latest" : definition.Id switch
    {
        "antigravity" => "https://antigravity.google/docs/changelog.md",
        "opencode" => "https://api.github.com/repos/anomalyco/opencode/releases/latest",
        _ => definition.Package is { } package ? "https://registry.npmjs.org/" + Uri.EscapeDataString(package) + "/latest" : null
    };
    internal static string? ParseMetadata(AgentDefinition definition, byte[] data, AgentInstallation? installation = null)
    {
        string? version;
        if (definition.Id == "antigravity")
        {
            // Scope strictly to CLI: the App and IDE have unrelated version numbers.
            var text = Encoding.UTF8.GetString(data);
            var section = Regex.Match(text, @"(?ms)^## Antigravity CLI\s*\r?$\n(?<body>.*?)(?=^## |\z)");
            version = section.Success ? Regex.Match(section.Groups["body"].Value, @"(?m)^### \[v(?<v>\d+\.\d+\.\d+)\]\([^\r\n]*[?&]tab=cli[&\s]").Groups["v"].Value : null;
        }
        else
        {
            using var json = JsonDocument.Parse(data);
            if (definition.Id == "opencode" && installation?.Method != "npm" || installation?.Method == "Native" && definition.Id is "claude" or "mimo")
            {
                if (json.RootElement.GetProperty("draft").GetBoolean() || json.RootElement.GetProperty("prerelease").GetBoolean()) return null;
                version = json.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v');
            }
            else
            {
                var expectedPackage = definition.Id == "opencode" && installation?.PackageId is "@opencode/cli" or "opencode-ai"
                    ? installation.PackageId
                    : definition.Package ?? installation?.PackageId;
                if (json.RootElement.GetProperty("name").GetString() != expectedPackage) return null;
                version = json.RootElement.GetProperty("version").GetString();
            }
        }
        return IsVersion(version) ? version : null;
    }
    private static bool IsVersion(string? value) => value is { Length: < 80 } && Regex.IsMatch(value, @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$");
    internal static int? Compare(string? left, string? right)
    {
        if (!IsVersion(left) || !IsVersion(right)) return null;
        var a = left!.Split('+')[0].Split('-', 2); var b = right!.Split('+')[0].Split('-', 2);
        if (!Version.TryParse(a[0], out var av) || !Version.TryParse(b[0], out var bv)) return null;
        var core = av.CompareTo(bv); if (core != 0) return core;
        if (a.Length == 1 || b.Length == 1) return a.Length == b.Length ? 0 : a.Length == 1 ? 1 : -1;
        var at = a[1].Split('.'); var bt = b[1].Split('.');
        for (var i = 0; i < Math.Min(at.Length, bt.Length); i++)
        {
            var an = long.TryParse(at[i], out var ai); var bn = long.TryParse(bt[i], out var bi);
            var part = an && bn ? ai.CompareTo(bi) : an != bn ? an ? -1 : 1 : string.CompareOrdinal(at[i], bt[i]);
            if (part != 0) return part;
        }
        return at.Length.CompareTo(bt.Length);
    }
    internal static bool Available(AgentSnapshot snapshot, AgentInstallation? selected = null) =>
        (selected is null ? snapshot.Installations : new[] { selected }).Any(i => i.Runnable && Compare(snapshot.LatestVersion, i.Version) is > 0);
    internal static string? UpdateReason(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? installation)
    {
        if (!Available(snapshot, installation)) return null;
        if (Supports(definition, snapshot, installation, AgentAction.Update)) return null;
        if (snapshot.Environment != "Windows") return "Automatic updates are not supported in this WSL environment.";
        if (installation?.Method == "WinGet") return "The new version has not been confirmed in the WinGet channel.";
        if (definition.Id == "mimo" && installation?.Method == "Native") return "MiMo's upgrade command could not be verified. Refresh installation or follow the official instructions.";
        return "Update available, but this installation method has no verified updater. See Details.";
    }
    internal static bool Supports(AgentDefinition definition, AgentSnapshot snapshot, AgentInstallation? selected, AgentAction action)
    {
        if (action == AgentAction.Doctor) return AgentDoctor.Supports(definition, selected);
        if (snapshot.Environment != "Windows") return action == AgentAction.Install && snapshot.State == AgentState.NotInstalled && snapshot.Installations.Length == 0 && AgentWslInstall.Package(definition.Id) is not null;
        if (action == AgentAction.Install) return snapshot.Installations.Length == 0 && (definition.Package is not null || definition.Id == "antigravity");
        if (action == AgentAction.Uninstall && (AgentRemoval.Supports(definition, selected) || definition.Id == "claude" && selected?.Method == "WinGet")) return true;
        var npm = selected?.Method == "npm" && (definition.Id == "opencode" ? selected.PackageId is "@opencode/cli" or "opencode-ai" : definition.Package is not null);
        var native = selected?.Method == "Native" && (definition.Id is "antigravity" or "claude" || definition.Id == "mimo" && selected.UpdateSupported);
        var winget = definition.Id == "claude" && selected?.Method == "WinGet" && snapshot.LatestSource == "WinGet";
        return action == AgentAction.Update ? (npm || native || winget) && Available(snapshot, selected) : npm;
    }
}
