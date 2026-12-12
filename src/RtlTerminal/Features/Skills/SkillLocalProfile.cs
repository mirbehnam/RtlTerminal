using System.Text.Json;
using RtlTerminal.Tools;
using static RtlTerminal.Skills.SkillIntegrity;

namespace RtlTerminal.Skills;

// Describes reviewed operations. A profile is evidence, never authority to run a command.
internal sealed record SkillLocalProfile(string Pricing, string[] Capabilities, string[] Exclusions,
    string[] Configuration, string[] Sources, string Finding, Dictionary<string, string> Tools, bool Reviewed)
{
    // Agent directories are readable outside the terminal. No current host controls their
    // process tree, inherited credentials, project inputs, relays or telemetry.
    internal bool CanExecuteLocally => false;

    internal static JsonElement Requirements(SkillEntry entry)
    {
        var upstream = entry.Data.GetProperty("dependencies");
        if (entry.LocalProfile is not { } profile) return upstream;
        // The general dependency list is disclosure only for profiled entries.
        var pins = profile.Tools.Select(t => ReviewedCli.Match(ToolRegistry.ForDependency(t.Key)?.Id ?? "",
            entry.Revision, t.Value)).OfType<ReviewedCli>();
        var minimumNode = pins.Select(p => Version.Parse(p.MinimumNode)).Max();
        var required = profile.Tools.Where(_ => profile.Reviewed).Select(t => new
        {
            id = t.Key,
            name = ToolRegistry.ForDependency(t.Key)?.Name ?? ToolRegistry.Manual(t.Key)?.Name ?? t.Key,
            versionConstraint = t.Value != "" ? "=" + t.Value :
                t.Key == "runtime/node" && minimumNode is not null ? ">=" + minimumNode : ""
        });
        return JsonSerializer.SerializeToElement(new { status = profile.Reviewed ? "audited" : "unverified", required, optional = Array.Empty<string>() });
    }

    internal static SkillLocalProfile? Read(SkillEntry entry, bool historicalSchema)
    {
        if (!entry.Data.TryGetProperty("localMode", out var mode))
        {
            Require(historicalSchema, "Missing local profile.");
            return null;
        }
        var evidence = mode.GetProperty("evidence");
        Require(evidence.Text("commit") == entry.Revision && evidence.Text("contentId") == entry.ContentId,
            "The local review refers to another skill revision.");
        static string[] Strings(JsonElement obj, string key) => obj.Array(key).Select(x => x.GetString()!).ToArray();
        var sources = Strings(evidence, "sources");
        var prefix = entry.Source.Text("repository") + "/blob/" + entry.Revision + "/";
        Require(sources.All(s => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal)
            && u.Host == "github.com" && u.UserInfo == "" && u.Query == ""), "Unpinned local evidence.");
        var ids = Strings(mode, "localDependencies");
        var tools = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var t in mode.Array("reviewedTools"))
        {
            var id = t.Text("id");
            Require(tools.TryAdd(id, t.Text("version")) && (!id.StartsWith("cli/", StringComparison.Ordinal) || t.Text("version").Length > 0),
                "Duplicate or unversioned CLI review.");
        }
        Require(tools.Count == ids.Length && ids.All(tools.ContainsKey), "Local dependencies and tool reviews disagree.");
        var pricing = mode.Text("pricing");
        var capabilities = Strings(mode, "freeCapabilities");
        var exclusions = Strings(mode, "excludedCloudCapabilities");
        var config = Strings(mode, "configuration");
        var security = entry.Data.GetProperty("security");
        var reviewed = entry.Status == "active" && pricing is "free" or "hybrid";
        if (reviewed)
        {
            Require(mode.GetProperty("localOnly").GetBoolean() &&
                new[] { "paidFallback", "automaticTransmission", "requiresAccount", "requiresApiKey" }
                    .All(k => mode.GetProperty(k).ValueKind == JsonValueKind.False) &&
                sources.Length > 0 && !string.IsNullOrWhiteSpace(evidence.Text("finding")) &&
                capabilities.Length > 0 && config.Length > 0 && (pricing != "hybrid" || exclusions.Length > 0)
                && !capabilities.Concat(exclusions).Concat(config).Concat(ids).Any(string.IsNullOrWhiteSpace),
                "Incomplete or unsafe local profile.");
            reviewed = security.Text("reviewStatus") is "metadata-checked" or "reviewed" &&
                security.GetProperty("automatedScan").Text("status") == "completed" &&
                entry.Data.GetProperty("license").Text("verificationStatus") == "matched";
        }
        return new(pricing, capabilities, exclusions, config, sources, evidence.Text("finding"), tools, reviewed);
    }
}
