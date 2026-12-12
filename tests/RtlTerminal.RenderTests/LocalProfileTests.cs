using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using RtlTerminal.Skills;

internal static partial class Program
{
    private static SkillBundle ProfileFixture()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Skills", "profiles-bundle.json.gz"));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<SkillBundle>(zip, SkillJson.Options)!;
    }

    private static void CheckLocalProfiles(SkillCatalog legacy)
    {
        var fixture = ProfileFixture();
        var catalog = SkillIntegrity.Validate(fixture);
        if (legacy.Version != "0.3.1" || legacy.Skills.Any(x => x.LocalProfile != null) ||
            catalog.Version != "0.5.0" || catalog.Skills.Length != 26 ||
            catalog.Skills.Count(x => x.LocalProfile is { Reviewed: true, Pricing: "free" }) != 14 ||
            catalog.Skills.Count(x => x.LocalProfile is { Reviewed: true, Pricing: "hybrid" }) != 7 ||
            catalog.Skills.Any(x => x.LocalProfile!.CanExecuteLocally))
            throw new Exception("Profile admission or isolation boundary regression.");

        void Reject(Action<JsonNode> edit)
        {
            var changed = RewriteSkillFile(fixture, "catalog.json", root => edit(root["skills"]![0]!));
            try { SkillIntegrity.Validate(changed); throw new Exception("Unsafe profile accepted."); }
            catch (InvalidDataException) { }
        }
        Reject(x => x.AsObject().Remove("localMode"));
        Reject(x => x["localMode"]!["evidence"]!["commit"] = new string('a', 40));
        Reject(x => x["localMode"]!["evidence"]!["contentId"] = "sha256:" + new string('a', 64));
        Reject(x => x["localMode"]!["reviewedTools"] = new JsonArray());
        foreach (var flag in new[] { "paidFallback", "requiresAccount", "requiresApiKey", "automaticTransmission" })
        {
            Reject(x => x["localMode"]![flag] = true);
            Reject(x => x["localMode"]![flag] = null);
        }
        Reject(x => x["localMode"]!["executionRestrictions"]!["credentials"] = "inherit");
        Reject(x => x["localMode"]!["executionRestrictions"]!["telemetry"] = true);
        Reject(x => x["localMode"]!["executionRestrictions"]!["network"] = "unrestricted");
        Reject(x => x["localMode"]!["executionRestrictions"]!["executeMetadata"] = true);
        var future = RewriteSkillFile(fixture, "catalog.json", root =>
        {
            root["catalogVersion"] = "0.6.1";
            root["skills"]![0]!["localMode"]!["pricing"] = "unknown";
        });
        var snapshot = JsonNode.Parse(future.Snapshot)!;
        snapshot["catalogVersion"] = "0.6.1";
        snapshot["snapshotVersion"] = "0.6.1";
        var next = SkillIntegrity.Validate(future with { Snapshot = JsonSerializer.SerializeToUtf8Bytes(snapshot) });
        if (next.Version != "0.6.1" || next.Skills[0].LocalProfile!.Reviewed) throw new Exception("Unknown pricing was trusted.");
        Console.WriteLine("PASS 0.3.1 / 0.5.0 / future local profiles, pinned evidence, denied risky execution policies.");
    }
}
