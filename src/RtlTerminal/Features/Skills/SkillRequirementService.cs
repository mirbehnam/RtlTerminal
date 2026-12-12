using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RtlTerminal.AI;
using RtlTerminal.Tools;

namespace RtlTerminal.Skills;

internal enum SkillRequirementState { Passed, Missing, Outdated, Unknown }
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
    internal async Task<string> ContextFingerprintAsync(SkillEntry entry, string? project, CancellationToken ct)
    {
        var metadata = SkillLocalProfile.Requirements(entry);
        var identity = new System.Text.StringBuilder(metadata.GetRawText()).Append('|').Append(entry.Revision).Append('|').Append(entry.ContentId).Append('|').Append(project)
            .Append('|').Append(TerminalCommandEnvironment.PathIdentity(TerminalCommandEnvironment.EffectivePath));
        void Stamp(string path)
        {
            try
            {
                var file = new FileInfo(path);
                identity.Append('|').Append(path).Append(':').Append(file.Exists ? file.Length : -1).Append(':').Append(file.Exists ? file.LastWriteTimeUtc.Ticks : 0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { identity.Append('|').Append(ex.GetType().Name); }
        }
        foreach (var dep in metadata.Array("required").Concat(metadata.Array("optional")))
        {
            var id = dep.Text("id");
            var definition = Tools.ToolRegistry.ForDependency(id);
            if (definition is not null || id.StartsWith("python-package/", StringComparison.Ordinal))
            {
                identity.Append('|').Append(Tools.ToolDetectionService.Revision(definition?.Id ?? "python"));
                var candidate = await probe(definition?.Executables[0] ?? "python", false, null, ct).ConfigureAwait(false);
                if (candidate.Path is { } path) Stamp(path);
            }
            if (ToolRegistry.Manual(id) is { Kind: DependencyKind.NodePackage or DependencyKind.Library, Package: { } package })
            {
                var roots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules") };
                for (var current = project; current is not null && roots.Count < 32; current = Path.GetDirectoryName(current)) roots.Add(Path.Combine(current, "node_modules"));
                foreach (var root in roots) Stamp(Path.Combine(root, package, "package.json"));
            }
        }
        if (project is not null)
        {
            Stamp(Path.Combine(project, ".venv", "pyvenv.cfg"));
            var site = Path.Combine(project, ".venv", "Lib", "site-packages");
            identity.Append('|').Append(Directory.Exists(site) ? Directory.GetLastWriteTimeUtc(site).Ticks : 0);
        }
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity.ToString())));
    }
    internal async Task<SkillRequirementResult[]> CheckAsync(SkillEntry entry, string? project, CancellationToken ct)
    {
        var result = new List<SkillRequirementResult>();
        var deps = SkillLocalProfile.Requirements(entry);
        foreach (var kind in new[] { "required", "optional" }) foreach (var dep in deps.Array(kind))
        {
            ct.ThrowIfCancellationRequested();
            var id = dep.Text("id"); var name = dep.Text("name"); var constraint = dep.Text("versionConstraint");
            SkillRequirementState state; string detail;
            try
            {
                if (entry.LocalProfile is not null && id.StartsWith("cli/", StringComparison.Ordinal))
                {
                    var cli = ToolRegistry.ForDependency(id);
                    var release = ReviewedCli.Match(cli?.Id ?? "", entry.Revision, entry.LocalProfile.Tools[id]);
                    var found = cli is null ? null : await probe(cli.Executables[0], false, null, ct).ConfigureAwait(false);
                    var version = release is null ? null : await release.InstalledVersionAsync(found?.Path, ct).ConfigureAwait(false);
                    state = release is null || found is null || found.AccessDenied || found.TimedOut || found.Error is not null
                        ? SkillRequirementState.Unknown : !found.Found ? SkillRequirementState.Missing :
                        version is null ? SkillRequirementState.Unknown : CheckVersion(version, constraint);
                    detail = version ?? UiText.Get("Manual verification or installation required");
                }
                else if (Tools.ToolRegistry.ForDependency(id) is { } definition)
                {
                    var tool = definition.Executables[0];
                    var minimum = Minimum(constraint);
                    var found = await probe(tool, true, minimum, ct).ConfigureAwait(false);
                    state = found.AccessDenied || found.TimedOut || found.Found && !found.Runnable ? SkillRequirementState.Unknown : !found.Found ? SkillRequirementState.Missing :
                        found.MeetsMinimumVersion == false ? SkillRequirementState.Outdated : constraint != "" && (minimum is null || found.MeetsMinimumVersion is null) ? SkillRequirementState.Unknown : SkillRequirementState.Passed;
                    detail = found.Error ?? found.Version ?? (found.Found ? "Found locally" : "Not installed");
                }
                else if (ToolRegistry.Manual(id)?.Kind == DependencyKind.PythonDistribution)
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
                else if (ToolRegistry.Manual(id) is { Kind: DependencyKind.NodePackage or DependencyKind.Library, Package: { } nameOnDisk })
                {
                    string? version = null;
                    var roots = new List<string>();
                    if (project is not null)
                        for (var directory = project; directory is not null; directory = Path.GetDirectoryName(directory)) roots.Add(Path.Combine(directory, "node_modules"));
                    if (entry.LocalProfile is null) roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules"));
                    foreach (var root in roots.Take(32))
                    {
                        var path = Path.Combine(root, nameOnDisk, "package.json");
                        if (!File.Exists(path) || new FileInfo(path).Length > 262144) continue;
                        var package = SkillJson.Parse(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
                        if (package.Text("name") == nameOnDisk) { version = package.Text("version"); break; }
                    }
                    state = version is null ? SkillRequirementState.Missing : CheckVersion(version, constraint);
                    detail = version ?? (entry.LocalProfile is null ? "Not found in project or standard global npm locations" : UiText.Get("Project package required"));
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
        if (constraint.StartsWith('='))
            return value == constraint[1..] ? SkillRequirementState.Passed : SkillRequirementState.Unknown;
        var minimum = Minimum(constraint);
        return minimum is not null && Version.TryParse(minimum, out var required) && Version.TryParse(value, out var version)
            ? version >= required ? SkillRequirementState.Passed : SkillRequirementState.Outdated : SkillRequirementState.Unknown;
    }
}
