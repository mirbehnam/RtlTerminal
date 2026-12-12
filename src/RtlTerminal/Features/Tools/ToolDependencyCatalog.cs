namespace RtlTerminal.Tools;

// Libraries are resolved within an interpreter or project. They are never executable
// definitions and never create global package-manager commands.
internal enum DependencyKind { PythonDistribution, NodePackage, Library, Browser }
internal sealed record ManualDependency(DependencyKind Kind, string Name, string Documentation, string? Package = null);

internal static partial class ToolRegistry
{
    internal static ManualDependency? Manual(string id)
    {
        if (id.StartsWith("python-package/", StringComparison.Ordinal) &&
            id[15..] is "anthropic" or "markitdown" or "mcp" or "openai" or "openpyxl" or "pandas" or
                "pdfplumber" or "playwright" or "pypdf" or "reportlab" or "pyyaml" or "pillow" or "imageio" or "numpy" or "bandit")
        {
            var package = id[15..];
            return new(DependencyKind.PythonDistribution, package switch
            {
                "pyyaml" => "PyYAML", "imageio" => "ImageIO", "pillow" => "Pillow", "numpy" => "NumPy",
                "mcp" => "MCP Python SDK", "playwright" => "Playwright", _ => package
            }, "https://pypi.org/project/" + package + "/", package);
        }
        if (id.StartsWith("node-package/", StringComparison.Ordinal) &&
            id[13..] is "docx" or "pptxgenjs" or "react-icons" or "parcel" or "html-inline" or "phaser")
            return new(DependencyKind.NodePackage, id[13..], "https://www.npmjs.com/package/" + id[13..], id[13..]);
        return id switch
        {
            "library/p5" => new(DependencyKind.Library, "p5.js", "https://p5js.org/download/", "p5"),
            "system-tool/chromium" => new(DependencyKind.Browser, "Chromium", "https://www.chromium.org/getting-involved/download-chromium/"),
            _ => null
        };
    }
}
