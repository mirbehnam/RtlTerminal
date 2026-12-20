using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RtlTerminal.AI;
using RtlTerminal.Downloads;

namespace RtlTerminal.Tools;

internal sealed record ScopedPackageRequest(string Id, string Constraint, string? Project, string Browser = "");
internal sealed record PackageObservation(bool Installed, bool Missing, string? Version, string Detail);
internal sealed record PackageInstallResult(bool Verified, string Detail);

/// <summary>Reviewed library providers shared by Skills and future tool consumers.
/// Commands come from this class and the local registry, never catalog prose.</summary>
internal sealed partial class ScopedPackageInstaller
{
    private readonly Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>> probe;
    private readonly Func<string, string[], string, CancellationToken, Task<(int Code, string Text, bool TimedOut)>> run;
    private readonly string? lockDirectory;
    private readonly Func<string[], CancellationToken, Task> invalidate;
    internal ScopedPackageInstaller(
        Func<string, bool, string?, CancellationToken, Task<DoctorToolProbeResult>>? probe = null,
        Func<string, string[], string, CancellationToken, Task<(int Code, string Text, bool TimedOut)>>? run = null,
        string? lockDirectory = null, Func<string[], CancellationToken, Task>? invalidate = null)
    {
        this.probe = probe ?? ((id, execute, minimum, ct) => ToolDetectionService.Shared.ProbeAsync(id, "Windows", execute, minimum, ct));
        this.run = run ?? DoctorToolProbe.RunProcessBoundedAsync;
        this.lockDirectory = lockDirectory;
        this.invalidate = invalidate ?? ((ids, ct) => ToolDetectionService.Shared.InvalidateAsync(ids, ct));
    }

    internal static bool Supports(ScopedPackageRequest request) =>
        ToolRegistry.Manual(request.Id) is { } definition &&
        (definition.Kind != DependencyKind.Browser || request.Browser is "hyperframes" or "python-playwright" or "playwright-cli" or "agent-browser") &&
        !(definition.Kind is DependencyKind.NodePackage or DependencyKind.Library && request.Project is not null &&
            File.Exists(Path.Combine(request.Project, "yarn.lock"))) &&
        SafeConstraint(request.Constraint) && (definition.Kind != DependencyKind.Browser || SupportsBrowserVersion(request)) && (request.Project is null ||
        Path.IsPathFullyQualified(request.Project) && !request.Project.StartsWith(@"\\", StringComparison.Ordinal) &&
        Directory.Exists(request.Project) && Path.GetPathRoot(request.Project) != Path.TrimEndingDirectorySeparator(request.Project));

    internal static bool SafeConstraint(string value) => value == "" ||
        Regex.IsMatch(value, @"^(?:=|>=)\d+\.\d+(?:\.\d+){0,2}$", RegexOptions.CultureInvariant);

    internal static bool Satisfies(string version, string constraint)
    {
        if (constraint == "") return true;
        if (constraint.StartsWith('=')) return version == constraint[1..];
        return constraint.StartsWith(">=", StringComparison.Ordinal) &&
            Version.TryParse(version, out var actual) && Version.TryParse(constraint[2..], out var minimum) && actual >= minimum;
    }

    internal async Task<string?> PythonAsync(string? project, CancellationToken ct)
    {
        if (project is not null)
        {
            var venv = Path.Combine(project, ".venv");
            DownloadIntegrity.NoLinks(venv);
            if (Directory.Exists(venv)) return File.Exists(Path.Combine(venv, "Scripts", "python.exe")) ?
                Path.Combine(venv, "Scripts", "python.exe") : null;
        }
        return (await probe("python", false, null, ct).ConfigureAwait(false)).Path;
    }

    internal async Task<string?> NodeRootAsync(string? project, CancellationToken ct)
    {
        if (project is not null) return Path.Combine(project, "node_modules");
        var npm = await probe("npm", false, null, ct).ConfigureAwait(false);
        if (npm.Path is null) return null;
        var result = await run(npm.Path, ["root", "--global"], Environment.SystemDirectory, ct).ConfigureAwait(false);
        var path = result.Text.Trim();
        return result.Code == 0 && !result.TimedOut && Path.IsPathFullyQualified(path) && !path.Contains('\n') ? path : null;
    }

    internal const string ReadPythonMetadata = """
import importlib.metadata as m,sys,sysconfig
roots=[sys.argv[2]] if sys.argv[2] else [sysconfig.get_path('purelib'),sysconfig.get_path('purelib',scheme='nt_user')]
norm=lambda s:s.lower().replace('_','-')
for d in m.distributions(path=roots):
 if norm(d.metadata.get('Name',''))==norm(sys.argv[1]):
  print(d.version)
  sys.exit(0)
sys.exit(3)
""";

    internal async Task<PackageObservation> CheckAsync(ScopedPackageRequest request, CancellationToken ct)
    {
        if (!Supports(request)) return new(false, false, null, "Manual verification or installation required");
        var definition = ToolRegistry.Manual(request.Id)!;
        if (definition.Kind == DependencyKind.Browser) return await CheckBrowserAsync(request, ct).ConfigureAwait(false);
        if (definition.Kind == DependencyKind.PythonDistribution)
        {
            if (request.Project is not null && !Directory.Exists(Path.Combine(request.Project, ".venv")))
                return new(false, true, null, "Not installed");
            var python = await PythonAsync(request.Project, ct).ConfigureAwait(false);
            if (python is null) return new(false, true, null, "Python is unavailable");
            var site = request.Project is not null && Directory.Exists(Path.Combine(request.Project, ".venv"))
                ? Path.Combine(request.Project, ".venv", "Lib", "site-packages") : "";
            var result = await run(python, ["-I", "-S", "-c", ReadPythonMetadata, definition.Package!, site], Environment.SystemDirectory, ct).ConfigureAwait(false);
            if (result.Code == 3) return new(false, true, null, "Not installed");
            var version = result.Text.Trim();
            return new(result.Code == 0 && !result.TimedOut && Satisfies(version, request.Constraint), false,
                result.Code == 0 ? version : null, result.Code == 0 ? version : "Could not verify this requirement");
        }
        var roots = new List<string>();
        if (request.Project is not null)
            for (var dir = request.Project; dir is not null && roots.Count < 32; dir = Path.GetDirectoryName(dir))
                roots.Add(Path.Combine(dir, "node_modules"));
        else if (await NodeRootAsync(null, ct).ConfigureAwait(false) is { } global) roots.Add(global);
        foreach (var root in roots)
        {
            var file = Path.Combine(root, definition.Package!, "package.json");
            if (!File.Exists(file) || new FileInfo(file).Length > 262144) continue;
            DownloadIntegrity.NoLinks(file);
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false));
            if (doc.RootElement.GetProperty("name").GetString() != definition.Package) continue;
            var version = doc.RootElement.GetProperty("version").GetString()!;
            return new(Satisfies(version, request.Constraint), false, version, version);
        }
        return new(false, true, null, "Not installed");
    }

    internal async Task<CommandPlan[]> PlansAsync(ScopedPackageRequest request, CancellationToken ct)
    {
        if (!ToolInstallationPolicy.IsHelperPackage(request.Id)) throw new NotSupportedException("Install manually");
        if (!Supports(request)) throw new NotSupportedException("Manual verification or installation required");
        var definition = ToolRegistry.Manual(request.Id)!;
        if (definition.Kind == DependencyKind.Browser) return await BrowserPlansAsync(request, ct).ConfigureAwait(false);
        var working = request.Project ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        DownloadIntegrity.NoLinks(working);
        var plans = new List<CommandPlan>();
        string executable;
        var args = new List<string>();
        var spec = definition.Package + (request.Constraint.StartsWith('=') ? "=" + request.Constraint : request.Constraint);
        if (definition.Kind == DependencyKind.PythonDistribution)
        {
            executable = await PythonAsync(request.Project, ct).ConfigureAwait(false) ??
                throw new NotSupportedException("Python is unavailable");
            if (request.Project is not null && !Directory.Exists(Path.Combine(request.Project, ".venv")))
            {
                plans.Add(new(Guid.NewGuid(), executable, ["-I", "-m", "venv", Path.Combine(request.Project, ".venv")],
                    Environment.SystemDirectory, "Windows", "Preparing: Python environment", "Python venv"));
                executable = Path.Combine(request.Project, ".venv", "Scripts", "python.exe");
            }
            // -I disables the user site, so pip rejects --user in that mode.
            if (request.Project is null) working = Environment.SystemDirectory;
            args.AddRange([request.Project is null ? "-E" : "-I", "-m", "pip", "--isolated", "install", "--disable-pip-version-check", "--no-input",
                "--index-url", "https://pypi.org/simple", "--only-binary=:all:"]);
            if (request.Project is null) args.Add("--user");
            args.Add(spec);
        }
        else
        {
            if (request.Project is not null && File.Exists(Path.Combine(request.Project, "yarn.lock")))
                throw new NotSupportedException("This project's Yarn installation requires manual review.");
            var manager = request.Project is not null && File.Exists(Path.Combine(request.Project, "pnpm-lock.yaml")) ? "pnpm" : "npm";
            executable = (await probe(manager, true, null, ct).ConfigureAwait(false)).Path ??
                throw new NotSupportedException("Node.js package manager is unavailable");
            args.Add(manager == "pnpm" ? "add" : "install");
            if (request.Project is null) args.Add("--global");
            else args.AddRange(["--save-dev", manager == "pnpm" ? "--dir" : "--prefix", request.Project]);
            args.AddRange(["--ignore-scripts", "--registry=https://registry.npmjs.org/"]);
            if (manager == "npm") args.AddRange(["--no-audit", "--no-fund"]);
            args.Add(definition.Package + (request.Constraint == "" ? "" : "@" + request.Constraint.TrimStart('=')));
        }
        plans.Add(new(Guid.NewGuid(), executable, args.ToArray(), working, "Windows", "Installing: " + definition.Name,
            definition.Kind == DependencyKind.PythonDistribution ? "pip" : "Node package manager"));
        return plans.ToArray();
    }

    internal async Task<PackageInstallResult> InstallAsync(ScopedPackageRequest request, TerminalCommandHost host, CancellationToken ct,
        IProgress<DownloadProgress>? progress = null)
    {
        if (!ToolInstallationPolicy.IsHelperPackage(request.Id)) throw new NotSupportedException("Install manually");
        if ((await CheckAsync(request, ct).ConfigureAwait(false)).Installed) return new(true, "Already installed");
        var identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            (request.Project ?? "user") + "|" + request.Id)));
        var lockRoot = lockDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Tools", ".locks");
        DownloadIntegrity.NoLinks(lockRoot); Directory.CreateDirectory(lockRoot);
        using var lease = await ArtifactCache.LockAsync(Path.Combine(lockRoot, identity + ".lock"), ct).ConfigureAwait(false);
        if ((await CheckAsync(request, ct).ConfigureAwait(false)).Installed) return new(true, "Already installed");
        try
        {
            // Use an existing Chrome installation when the pinned shell is absent.
            // An explicit browser override always belongs to the user.
            if (request.Id == "system-tool/chromium" && request.Browser == "hyperframes" && Supports(request))
            {
                ct.ThrowIfCancellationRequested();
                if (request.Constraint == "" && ConfiguredHyperframesBrowser() is null && FindInstalledChrome() is { } chrome)
                    ConfigureInstalledChrome(chrome);
                else if (!File.Exists(HyperframesChromePath()))
                    await DownloadHyperframesChromeAsync(ct, progress).ConfigureAwait(false);
                await PreferVerifiedHyperframesProbeAsync(ct).ConfigureAwait(false);
                var configured = await CheckAsync(request, ct).ConfigureAwait(false);
                return new(configured.Installed, configured.Detail);
            }
            var plans = await PlansAsync(request, ct).ConfigureAwait(false);
            for (var index = 0; index < plans.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                var plan = plans[index];
                if (index == plans.Length - 1)
                    plan = plan with { Verify = async token => (await CheckAsync(request, token).ConfigureAwait(false)).Installed };
                else if (plan.Method == "Python venv" && request.Project is not null)
                    plan = plan with { Verify = _ => Task.FromResult(File.Exists(Path.Combine(request.Project, ".venv", "Scripts", "python.exe"))) };
                var result = await host(plan, ct).ConfigureAwait(false);
                if (result.Cancelled) throw new OperationCanceledException(ct);
                if (result.ExitCode != 0 || result.Verified == false) return new(false, "Dependency installation failed");
            }
            var verified = await CheckAsync(request, ct).ConfigureAwait(false);
            return new(verified.Installed, verified.Detail);
        }
        finally { await invalidate([request.Id,
            request.Id.StartsWith("python-package/", StringComparison.Ordinal) ? "python" : "node"], CancellationToken.None).ConfigureAwait(false); }
    }
}
