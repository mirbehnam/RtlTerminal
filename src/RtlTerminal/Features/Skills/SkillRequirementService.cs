using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RtlTerminal.AI;

namespace RtlTerminal.Skills;

internal enum SkillRequirementState { Passed, Missing, Unknown }
internal sealed record SkillRequirementResult(string Id, string Name, bool Optional, SkillRequirementState State, string Detail);

// Fixed reviewed ID mappings only. Catalog text is never used as a command.
internal sealed class SkillRequirementService
{
    private readonly Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>> probe;
    internal SkillRequirementService(DoctorToolProbe? probe = null, Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>>? testProbe = null)
    {
        var toolProbe = probe ?? new();
        this.probe = testProbe ?? ((tool, run, minimum, ct) => toolProbe.ProbeAsync(tool, "Windows", run, minimum, ct));
    }
    private static readonly Dictionary<string, string> tools = new(StringComparer.Ordinal)
    {
        ["runtime/python"] = "python", ["runtime/node"] = "node", ["runtime/npm"] = "npm", ["runtime/git"] = "git",
        ["runtime/pnpm"] = "pnpm", ["runtime/uv"] = "uv", ["system-tool/ffmpeg"] = "ffmpeg", ["system-tool/ffprobe"] = "ffprobe",
        ["system-tool/libreoffice"] = "soffice", ["system-tool/imagemagick"] = "magick",
        ["cli/agent-browser"] = "agent-browser", ["cli/agent-desktop"] = "agent-desktop", ["cli/hyperframes"] = "hyperframes", ["cli/playwright-cli"] = "playwright-cli"
    };
    private static readonly string[] pythonPackages = ["anthropic", "markitdown", "mcp", "openai", "openpyxl", "pandas", "pdfplumber", "playwright", "pypdf", "reportlab"];
    private static readonly string[] nodePackages = ["docx", "pptxgenjs", "react-icons"];
    internal async Task<SkillRequirementResult[]> CheckAsync(SkillEntry entry, string? project, CancellationToken ct)
    {
        var result = new List<SkillRequirementResult>();
        var deps = entry.Data.GetProperty("dependencies");
        foreach (var kind in new[] { "required", "optional" }) foreach (var dep in deps.Array(kind))
        {
            ct.ThrowIfCancellationRequested();
            var id = dep.Text("id"); var name = dep.Text("name"); var constraint = dep.Text("versionConstraint");
            SkillRequirementState state; string detail;
            try
            {
                if (tools.TryGetValue(id, out var tool))
                {
                    var minimum = Minimum(constraint);
                    var found = await probe(tool, true, minimum, ct).ConfigureAwait(false);
                    state = found.AccessDenied || found.TimedOut || found.Found && !found.Runnable ? SkillRequirementState.Unknown : !found.Found ? SkillRequirementState.Missing :
                        found.MeetsMinimumVersion == false ? SkillRequirementState.Missing : constraint != "" && (minimum is null || found.MeetsMinimumVersion is null) ? SkillRequirementState.Unknown : SkillRequirementState.Passed;
                    detail = found.Error ?? found.Version ?? (found.Found ? "Found locally" : "Not installed");
                }
                else if (id.StartsWith("python-package/", StringComparison.Ordinal) && pythonPackages.Contains(id[15..], StringComparer.Ordinal))
                {
                    var python = await probe("python", false, null, ct).ConfigureAwait(false);
                    if (python.Path is null) { state = python.AccessDenied ? SkillRequirementState.Unknown : SkillRequirementState.Missing; detail = "Python is unavailable"; }
                    else
                    {
                        const string script = "import importlib.metadata as m,sys,sysconfig\nroots=[sys.argv[2]] if sys.argv[2] else [sysconfig.get_path('purelib'),sysconfig.get_path('purelib',scheme='nt_user')]\nnorm=lambda s:s.lower().replace('_','-')\nfor d in m.distributions(path=roots):\n if norm(d.metadata.get('Name',''))==norm(sys.argv[1]):\n  print(d.version)\n  sys.exit(0)\nsys.exit(3)";
                        var projectSite = project is not null && Directory.Exists(Path.Combine(project, ".venv")) ? Path.Combine(project, ".venv", "Lib", "site-packages") : "";
                        // -I -S avoids project imports, sitecustomize and .pth execution.
                        // Only distribution metadata is read, including user site or the selected project venv.
                        var read = await DoctorToolProbe.RunProcessBoundedAsync(python.Path, ["-I", "-S", "-c", script, id[15..], projectSite], Environment.SystemDirectory, ct).ConfigureAwait(false);
                        state = read.TimedOut ? SkillRequirementState.Unknown : read.Code == 3 ? SkillRequirementState.Missing : read.Code != 0 ? SkillRequirementState.Unknown : CheckVersion(read.Text.Trim(), constraint);
                        detail = read.Code == 0 ? read.Text.Trim() + " · " + UiText.Get("Default Python environment") : "Not found in the default Python environment";
                        if (projectSite != "") detail = read.Code == 0 ? read.Text.Trim() + " · .venv" : "Not found in the project virtual environment";
                    }
                }
                else if (id.StartsWith("node-package/", StringComparison.Ordinal) && nodePackages.Contains(id[13..], StringComparer.Ordinal))
                {
                    var nameOnDisk = id[13..]; string? version = null;
                    var roots = new List<string>();
                    if (project is not null)
                        for (var directory = project; directory is not null; directory = Path.GetDirectoryName(directory)) roots.Add(Path.Combine(directory, "node_modules"));
                    roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules"));
                    foreach (var root in roots.Take(32))
                    {
                        var path = Path.Combine(root, nameOnDisk, "package.json");
                        if (!File.Exists(path) || new FileInfo(path).Length > 262144) continue;
                        var package = SkillJson.Parse(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
                        if (package.Text("name") == nameOnDisk) { version = package.Text("version"); break; }
                    }
                    state = version is null ? SkillRequirementState.Missing : CheckVersion(version, constraint);
                    detail = version ?? "Not found in project or standard global npm locations";
                }
                else { state = SkillRequirementState.Unknown; detail = "Requires manual verification"; }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Skill requirement {0}: {1}", id, ex.GetType().Name); state = SkillRequirementState.Unknown; detail = "Could not verify this requirement"; }
            result.Add(new(id, name, kind == "optional", state, detail));
        }
        return result.ToArray();
    }
    internal static string? Minimum(string constraint) => Regex.Match(constraint, @"^>=\s*(\d+(?:\.\d+){1,3})$", RegexOptions.CultureInvariant).Groups[1] is { Success: true } match ? match.Value : null;
    internal static SkillRequirementState CheckVersion(string value, string constraint)
    {
        if (constraint == "") return SkillRequirementState.Passed;
        var minimum = Minimum(constraint);
        return minimum is not null && Version.TryParse(minimum, out var required) && Version.TryParse(value, out var version)
            ? version >= required ? SkillRequirementState.Passed : SkillRequirementState.Missing : SkillRequirementState.Unknown;
    }
}
