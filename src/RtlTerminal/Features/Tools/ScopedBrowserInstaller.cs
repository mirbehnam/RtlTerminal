using System.IO;
using System.Text.Json;
using RtlTerminal.Downloads;

namespace RtlTerminal.Tools;

internal sealed partial class ScopedPackageInstaller
{
    // Review: HyperFrames engine chromeHostCeiling.ts at f2aa3c6 and 18d67e1.
    private const string HyperframesChrome = "158.0.8127.107";
    private const string HyperframesBrowserVariable = "HYPERFRAMES_BROWSER_PATH";
    private static string? ConfiguredHyperframesBrowser() => ReadToolOverride(HyperframesBrowserVariable);

    private static string? ReadToolOverride(string name) =>
        new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine }
            .Select(target => Environment.GetEnvironmentVariable(name, target))
            .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));

    private static string? FindInstalledChrome()
    {
        var directories = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.LocalApplicationData };
        foreach (var directory in directories.Select(folder => Environment.GetFolderPath(folder)).Where(path => path.Length > 0).Distinct())
        {
            var path = Path.Combine(directory, "Google", "Chrome", "Application", "chrome.exe");
            if (!File.Exists(path)) continue;
            var metadata = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            if (metadata.ProductName == "Google Chrome" && Version.TryParse(metadata.ProductVersion, out _)) return path;
        }
        return null;
    }

    private static void ConfigureInstalledChrome(string path)
    {
        DownloadIntegrity.NoLinks(path);
        if (ConfiguredHyperframesBrowser() is not null) return;
        Environment.SetEnvironmentVariable(HyperframesBrowserVariable, path, EnvironmentVariableTarget.User);
        Environment.SetEnvironmentVariable(HyperframesBrowserVariable, path, EnvironmentVariableTarget.Process);
    }

    private static async Task PreferVerifiedHyperframesProbeAsync(CancellationToken ct)
    {
        const string name = "HYPERFRAMES_FFPROBE_PATH";
        if (ReadToolOverride(name) is not null) return;
        var tool = await ToolDetectionService.Shared.ObserveAsync("ffprobe", "Windows", true, ct, force: true).ConfigureAwait(false);
        if (!tool.Verified || tool.Result.BrokenFirstPath is null || tool.Result.Path is not { } workingPath ||
            ReadToolOverride(name) is not null) return;
        ct.ThrowIfCancellationRequested();
        Environment.SetEnvironmentVariable(name, workingPath, EnvironmentVariableTarget.User);
        Environment.SetEnvironmentVariable(name, workingPath, EnvironmentVariableTarget.Process);
    }
    private async Task<string?> BrowserPathAsync(ScopedPackageRequest request, CancellationToken ct)
    {
        if (request.Browser == "hyperframes")
            return ConfiguredHyperframesBrowser() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "puppeteer",
                "chrome-headless-shell", "win64-" + HyperframesChrome, "chrome-headless-shell-win64", "chrome-headless-shell.exe");
        if (request.Browser == "agent-browser")
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agent-browser");
            if (!Directory.Exists(root)) return null;
            DownloadIntegrity.NoLinks(root);
            foreach (var dir in Directory.EnumerateDirectories(root, "chrome-*").Take(32).OrderDescending())
                foreach (var relative in new[] { "chrome.exe", "chrome-win64/chrome.exe" })
                    if (File.Exists(Path.Combine(dir, relative))) return Path.Combine(dir, relative);
            return null;
        }
        string? browserManifest = null;
        if (request.Browser == "python-playwright")
        {
            var python = await PythonAsync(request.Project, ct).ConfigureAwait(false);
            if (python is null) return null;
            const string script = """
import importlib.metadata as m,sys,sysconfig
roots=[sys.argv[1]] if sys.argv[1] else [sysconfig.get_path('purelib'),sysconfig.get_path('purelib',scheme='nt_user')]
for d in m.distributions(path=roots):
 if d.metadata.get('Name','').lower()=='playwright':
  print(d.locate_file('playwright/driver/package/browsers.json'))
  break
""";
            var site = request.Project is null ? "" : Path.Combine(request.Project, ".venv", "Lib", "site-packages");
            var result = await run(python, ["-I", "-S", "-c", script, site], Environment.SystemDirectory, ct).ConfigureAwait(false);
            if (result.Code == 0 && !result.TimedOut) browserManifest = result.Text.Trim();
        }
        else if (request.Browser == "playwright-cli")
        {
            var root = await NodeRootAsync(null, ct).ConfigureAwait(false);
            if (root is not null)
                browserManifest = Path.Combine(root, "@playwright", "cli", "node_modules", "playwright-core", "browsers.json");
        }
        if (string.IsNullOrEmpty(browserManifest) || !Path.IsPathFullyQualified(browserManifest) || !File.Exists(browserManifest) ||
            new FileInfo(browserManifest).Length > 262144) return null;
        DownloadIntegrity.NoLinks(browserManifest);
        using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(browserManifest, ct).ConfigureAwait(false));
        var browser = doc.RootElement.GetProperty("browsers").EnumerateArray().FirstOrDefault(b => b.GetProperty("name").GetString() == "chromium");
        if (browser.ValueKind != JsonValueKind.Object) return null;
        var revision = browser.GetProperty("revision").GetString();
        if (revision is null || revision.Any(c => c is < '0' or > '9')) return null;
        var cache = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
        if (cache == "0") cache = Path.Combine(Path.GetDirectoryName(browserManifest)!, ".local-browsers");
        if (string.IsNullOrEmpty(cache)) cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright");
        if (!Path.IsPathFullyQualified(cache)) return null;
        foreach (var file in new[] { "chrome-win64/chrome.exe", "chrome-win/chrome.exe" })
        {
            var path = Path.Combine(cache, "chromium-" + revision, file);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private async Task<PackageObservation> CheckBrowserAsync(ScopedPackageRequest request, CancellationToken ct)
    {
        var path = await BrowserPathAsync(request, ct).ConfigureAwait(false);
        var configured = request.Browser == "hyperframes" && ConfiguredHyperframesBrowser() is not null;
        if (configured && (path is null || !Path.IsPathFullyQualified(path) || !File.Exists(path)))
            return new(false, false, null, "HyperFrames browser override does not point to an existing executable");
        if (path is null || !File.Exists(path)) return new(false, true, null, "Not installed");
        DownloadIntegrity.NoLinks(path);
        // Chrome on Windows is a GUI executable. Inspect its version resource without launching it.
        var metadata = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        var version = metadata.ProductVersion ?? metadata.FileVersion;
        var okay = Version.TryParse(version, out _) &&
            (request.Browser != "hyperframes" || configured || version == HyperframesChrome);
        var detail = configured ? "Configured Chrome · " + version : version;
        return new(okay, false, okay ? version : null, okay ? detail! : "Could not verify this requirement");
    }

    private async Task<CommandPlan[]> BrowserPlansAsync(ScopedPackageRequest request, CancellationToken ct)
    {
        if (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new NotSupportedException("Reviewed browser installation supports Windows x64 only.");
        string executable;
        string[] args;
        if (request.Browser == "python-playwright")
        {
            executable = await PythonAsync(request.Project, ct).ConfigureAwait(false) ?? throw new NotSupportedException("Python is unavailable");
            args = request.Project is null ? ["-m", "playwright", "install", "chromium"] : ["-I", "-m", "playwright", "install", "chromium"];
        }
        else
        {
            var node = await probe("node", true, null, ct).ConfigureAwait(false);
            var root = await NodeRootAsync(null, ct).ConfigureAwait(false) ?? throw new NotSupportedException("Node.js package manager is unavailable");
            executable = node.Path ?? throw new NotSupportedException("Node.js is unavailable");
            if (request.Browser == "hyperframes")
            {
                var package = Path.Combine(root, "hyperframes", "package.json");
                DownloadIntegrity.NoLinks(package);
                args = ["-e", HyperframesDownload, package];
            }
            else if (request.Browser == "agent-browser")
            {
                var entry = Path.Combine(root, "agent-browser", "bin", "agent-browser.js");
                DownloadIntegrity.NoLinks(entry);
                args = [entry, "install"];
            }
            else
            {
                var cli = Path.Combine(root, "@playwright", "cli", "node_modules", "playwright", "cli.js");
                DownloadIntegrity.NoLinks(cli);
                if (!File.Exists(cli)) throw new NotSupportedException("The installed Playwright CLI layout requires manual review.");
                args = [cli, "install", "chromium"];
            }
        }
        return [new(Guid.NewGuid(), executable, args, Environment.SystemDirectory, "Windows", "Installing: Chromium",
            "Reviewed browser installer")];
    }

    // Only the pinned headless shell is acquired. No HyperFrames operations are invoked.
    private const string HyperframesDownload = """
(async()=>{
 const {createRequire}=require('node:module');
 const {pathToFileURL}=require('node:url');
 const path=require('node:path');
 const fs=require('node:fs');
 const pkg=process.argv[1];
 const metadata=JSON.parse(fs.readFileSync(pkg,'utf8'));
 if(metadata.name!=='hyperframes'||!['0.10.26','0.10.36'].includes(metadata.version))throw Error('Unreviewed HyperFrames package');
 const resolve=createRequire(pkg);
 const {install,Browser,BrowserPlatform}=await import(pathToFileURL(resolve.resolve('@puppeteer/browsers')).href);
 await install({browser:Browser.CHROMEHEADLESSSHELL,buildId:'158.0.8127.107',platform:BrowserPlatform.WIN64,
  cacheDir:path.join(require('node:os').homedir(),'.cache','puppeteer')});
})().catch(e=>{console.error(e.message);process.exit(1)});
""";
}
