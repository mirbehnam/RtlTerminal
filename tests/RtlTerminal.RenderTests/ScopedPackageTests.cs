using System.IO;
using System.Text.Json;
using RtlTerminal.Tools;
using RtlTerminal.AI;

internal static partial class Program
{
    private static async Task CheckScopedPackageProviders()
    {
        var root = Directory.CreateTempSubdirectory("rtl-package-fixtures-").FullName;
        var project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
        var global = Directory.CreateDirectory(Path.Combine(root, "global-node")).FullName;
        var python = Path.Combine(root, "python.exe");
        var node = Path.Combine(root, "node.exe"); var npm = Path.Combine(root, "npm.cmd"); var pnpm = Path.Combine(root, "pnpm.cmd");
        foreach (var path in new[] { python, node, npm, pnpm }) await File.WriteAllTextAsync(path, "fixture only");
        var installed = new Dictionary<string, string>(StringComparer.Ordinal);
        var invalidated = new HashSet<string>();
        var calls = new List<RtlTerminal.CommandPlan>();
        Task<DoctorToolProbeResult> Probe(string id, bool run, string? minimum, CancellationToken ct) =>
            Task.FromResult(new DoctorToolProbeResult(id, id, "Windows", true, true,
                id switch { "python" => python, "node" => node, "npm" => npm, _ => pnpm }, "24.0.0", []));
        Task<(int Code, string Text, bool TimedOut)> Run(string exe, string[] args, string cwd, CancellationToken ct)
        {
            if (args.SequenceEqual(new[] { "root", "--global" })) return Task.FromResult((0, global, false));
            if (args.Length > 4 && args[3] == ScopedPackageInstaller.ReadPythonMetadata)
                return Task.FromResult(installed.TryGetValue(args[4], out var version) ? (0, version, false) : (3, "", false));
            throw new Exception("Unexpected probe: " + string.Join(" ", args));
        }
        var provider = new ScopedPackageInstaller(Probe, Run, Path.Combine(root, "locks"),
            (ids, _) => { foreach (var id in ids) invalidated.Add(id); return Task.CompletedTask; });
        async Task<RtlTerminal.CommandResult> Host(RtlTerminal.CommandPlan plan, CancellationToken ct)
        {
            calls.Add(plan);
            if (plan.Arguments.Contains("venv"))
            {
                var bin = Directory.CreateDirectory(Path.Combine(project, ".venv", "Scripts")).FullName;
                await File.WriteAllTextAsync(Path.Combine(bin, "python.exe"), "fixture only", ct);
            }
            else if (plan.Arguments.Contains("pip"))
            {
                var spec = plan.Arguments.Last(); var name = spec.Split('=', '>')[0]; installed[name] = "2.0.0";
            }
            else
            {
                var spec = plan.Arguments.Last(); var name = spec.Split('@')[0];
                var modules = plan.Arguments.Contains("--global") ? global : Path.Combine(project, "node_modules");
                var package = Directory.CreateDirectory(Path.Combine(modules, name)).FullName;
                await File.WriteAllBytesAsync(Path.Combine(package, "package.json"),
                    JsonSerializer.SerializeToUtf8Bytes(new { name, version = "2.0.0" }), ct);
            }
            return new(0, false);
        }
        try
        {
            var browserCache = Directory.CreateDirectory(Path.Combine(root, ".agent-browser", "browsers", "chrome-159.0.8154.59", "chrome-win64")).FullName;
            var cachedChrome = Path.Combine(browserCache, "chrome.exe");
            await File.WriteAllTextAsync(cachedChrome, "fixture only");
            if (ScopedPackageInstaller.CachedAgentBrowser(root) != cachedChrome)
                throw new Exception("Previously installed Agent Browser Chromium cache was not recognized.");
            foreach (var bad in new[] { new ScopedPackageRequest("python-package/unreviewed", "", project),
                new ScopedPackageRequest("node-package/docx", "; exit", project), new ScopedPackageRequest("library/p5", "=1.2.3 & exit", null) })
                if (ScopedPackageInstaller.Supports(bad)) throw new Exception("Untrusted package or constraint accepted.");
            var yaml = new ScopedPackageRequest("python-package/pyyaml", ">=1.0.0", project);
            var result = await provider.InstallAsync(yaml, Host, default);
            if (!result.Verified || calls.Count != 2 || !calls[0].Arguments.Contains("venv") ||
                calls[1].Arguments.Contains("--user") || !calls[1].Arguments.Contains("--only-binary=:all:"))
                throw new Exception("Project Python package escaped its venv or omitted verification.");
            var before = calls.Count; await provider.InstallAsync(yaml, Host, default);
            if (calls.Count != before) throw new Exception("Verified package was installed twice.");
            var userPython = (await provider.PlansAsync(new("python-package/pypdf", "", null), default)).Single();
            if (userPython.Arguments[0] != "-E" || !userPython.Arguments.Contains("--user") ||
                userPython.WorkingDirectory != Environment.SystemDirectory)
                throw new Exception("Global Python installation disabled the user site or inherited the project directory.");
            var document = new ScopedPackageRequest("node-package/docx", "=2.0.0", project);
            if (!(await provider.InstallAsync(document, Host, default)).Verified ||
                calls.Last().Arguments.Contains("--global") || !calls.Last().Arguments.Contains("docx@2.0.0"))
                throw new Exception("Project Node library did not preserve scope/version.");
            var library = new ScopedPackageRequest("library/p5", "", null);
            if (!(await provider.InstallAsync(library, Host, default)).Verified || !calls.Last().Arguments.Contains("--global"))
                throw new Exception("Global library context failed.");
            await File.WriteAllTextAsync(Path.Combine(project, "pnpm-lock.yaml"), "fixture");
            var parcel = await provider.PlansAsync(new("node-package/parcel", "", project), default);
            if (parcel.Last().Executable != pnpm || parcel.Last().Arguments[0] != "add") throw new Exception("Existing pnpm context was ignored.");
            await File.WriteAllTextAsync(Path.Combine(project, "yarn.lock"), "fixture");
            if (ScopedPackageInstaller.Supports(document)) throw new Exception("Unsupported Yarn layout was silently changed.");
            File.Delete(Path.Combine(project, "yarn.lock"));
            var fail = await provider.InstallAsync(new("python-package/mcp", "", project), (_, _) => Task.FromResult(new RtlTerminal.CommandResult(1, false)), default);
            if (fail.Verified) throw new Exception("Failed installer was reported as verified.");
            var zero = await provider.InstallAsync(new("python-package/mcp", "", project), (_, _) => Task.FromResult(new RtlTerminal.CommandResult(0, false)), default);
            if (zero.Verified) throw new Exception("Exit-code-only package success accepted.");
            if (!invalidated.Contains("python") || !invalidated.Contains("node")) throw new Exception("Requirement caches were not invalidated.");

            if (!ScopedPackageInstaller.Supports(new("system-tool/chromium", "=158.0.8127.107", null, "hyperframes")) ||
                ScopedPackageInstaller.Supports(new("system-tool/chromium", "=159.0.0.0", null, "hyperframes")) ||
                ScopedPackageInstaller.Supports(new("system-tool/chromium", "=158.0.8127.107", null, "python-playwright")))
                throw new Exception("Browser version constraints were ignored.");
            var playwright = await provider.PlansAsync(new("system-tool/chromium", "", project, "python-playwright"), default);
            if (!playwright.Single().Arguments.SequenceEqual(new[] { "-I", "-m", "playwright", "install", "chromium" }))
                throw new Exception("Python browser provider command changed.");
            if (ScopedPackageInstaller.Supports(new("system-tool/chromium", "", null, "unreviewed")))
                throw new Exception("Unreviewed browser consumer accepted.");
            Console.WriteLine("PASS reviewed scoped package providers, venv creation, exact versions, pnpm, global scope, binary-only pip, independent verification, invalidation and browser acquisition plans (controlled hosts)");
        }
        finally { Directory.Delete(root, true); }
    }
}
