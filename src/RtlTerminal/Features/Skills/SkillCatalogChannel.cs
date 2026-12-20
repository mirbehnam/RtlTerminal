namespace RtlTerminal.Skills;

// Trusted application configuration, never selected by remote catalog metadata.
internal static class SkillCatalogChannel
{
    internal const string Legacy = "main", Current = "catalog-v2";
    internal static void Validate(string channel) => SkillIntegrity.Require(channel is Legacy or Current, "Unsupported catalog channel.");
    internal static Uri Resolver(string channel) => channel == Current
        ? new("https://api.github.com/repos/mirbehnam/RtlTerminal-Skills/commits/catalog-v2")
        : new("https://api.github.com/repos/mirbehnam/RtlTerminal-Skills/git/ref/heads/main");
}
