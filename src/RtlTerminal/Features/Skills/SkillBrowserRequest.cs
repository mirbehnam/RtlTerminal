using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal static class SkillBrowserRequest
{
    internal static string Consumer(SkillEntry entry)
    {
        var tools = entry.LocalProfile?.Tools;
        if (tools is null) return "";
        foreach (var (id, name) in new[] { ("hyperframes", "hyperframes"), ("agent-browser", "agent-browser"), ("playwright-cli", "playwright-cli") })
            if (tools.TryGetValue("cli/" + id, out var version) && ReviewedCli.Match(id, entry.Revision, version) is not null) return name;
        return tools.ContainsKey("python-package/playwright") ? "python-playwright" : "";
    }
}
