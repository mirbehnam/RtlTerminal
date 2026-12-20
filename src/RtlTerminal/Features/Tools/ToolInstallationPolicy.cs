namespace RtlTerminal.Tools;

// Positive, local review list. A command, package ID or remote dependency prefix
// is not installation authority. Detection remains available for manual tools.
internal static class ToolInstallationPolicy
{
    internal static bool IsHelper(ToolDefinition tool) =>
        ReferenceEquals(ToolRegistry.Find(tool.Id), tool) && tool.Id is
            "ffmpeg" or "ffprobe" or "python" or "node" or "npm" or "git" or
            "imagemagick" or "pandoc" or "typst" or "jq" or "yq" or "ripgrep" or
            "fd" or "gh" or "uv" or "uvx" or "pnpm" or "7zip" or "sqlite" or
            "hyperframes" or "agent-browser" or "agent-desktop" or "playwright-cli";

    internal static bool IsHelperPackage(string id) => ToolRegistry.Manual(id) is
        { Kind: DependencyKind.PythonDistribution or DependencyKind.NodePackage or DependencyKind.Library };

    internal static void RequireHelper(ToolDefinition tool)
    {
        if (!IsHelper(tool)) throw new NotSupportedException("Install manually");
    }
}
