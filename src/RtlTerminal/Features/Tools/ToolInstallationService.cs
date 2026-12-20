using System.Diagnostics;
using System.IO;
using System.Text;
using RtlTerminal.AI;
using RtlTerminal.Downloads;

namespace RtlTerminal.Tools;

internal sealed record ToolInstallationPlan(ToolDefinition Tool, string Environment, string Scope, string Source,
    string? Destination, CommandPlan? Command, bool Portable, ReviewedCli? Release = null, bool Unattended = false, string? MinimumVersion = null)
{
    internal string Method => Portable ? "Verified portable archive" : Command!.Method;
    internal string Preview => Command?.Command ?? Source;
}
internal sealed record ToolOperationProgress(string Stage, DownloadProgress? Download = null);
internal sealed record ToolInstallationResult(bool Verified, bool Cancelled, int? ExitCode, string Message, ToolObservation[] Components);

/// <summary>Local registry plans only; package-manager output stays in the existing real terminal host.</summary>
internal sealed class ToolInstallationService
{
    private readonly ToolDetectionService detection;
    private readonly string root;
    private readonly Func<DownloadService> downloadFactory;
    private readonly string? cacheDirectory;
    private readonly Action<string[]> publishPaths;
    internal ToolInstallationService(ToolDetectionService? detection = null, string? root = null, Func<DownloadService>? downloadFactory = null, string? cacheDirectory = null, Action<string[]>? publishPaths = null)
    {
        this.detection = detection ?? ToolDetectionService.Shared;
        this.root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Tools");
        this.downloadFactory = downloadFactory ?? (() => new());
        this.cacheDirectory = cacheDirectory;
        this.publishPaths = publishPaths ?? DoctorPathRepair.PublishUserTools;
    }
    internal async Task<ToolInstallationPlan> PlanAsync(ToolDefinition tool, string environment, string workingDirectory,
        CancellationToken ct, bool preferPortable = false, ReviewedCli? release = null, bool unattended = false, string? minimumVersion = null)
    {
        if (!ReferenceEquals(ToolRegistry.Find(tool.Id), tool)) throw new NotSupportedException("Only reviewed local tool definitions can create installation plans.");
        ToolInstallationPolicy.RequireHelper(tool);
        release?.Validate(tool);
        if (minimumVersion is not null && (tool.Id != "node" || !Version.TryParse(minimumVersion, out _)))
            throw new NotSupportedException("Unsupported runtime upgrade");
        if (environment != "Windows" || release is null && !tool.CanInstallOnWindows)
            throw new NotSupportedException("Automatic installation is not supported in this environment. Use the official documentation.");
        var observed = await detection.ObserveAsync(tool.Id, environment, release is null, ct, force: true).ConfigureAwait(false);
        var brokenMedia = tool.Package.Id == "ffmpeg-distribution" && observed.State == ToolState.NotRunnable;
        if (tool.Package.Id == "ffmpeg-distribution" && !observed.Verified)
            foreach (var component in tool.Package.Components.Where(id => id != tool.Id))
            {
                var sibling = await detection.ObserveAsync(component, environment, true, ct, force: true).ConfigureAwait(false);
                brokenMedia |= sibling.Verified && observed.State == ToolState.NotInstalled || sibling.State == ToolState.NotRunnable;
            }
        if (release is not null && observed.Result.Found)
            throw new InvalidOperationException("An existing CLI requires manual review. It will not be overwritten.");
        if (observed.Verified)
        {
            var complete = true;
            foreach (var component in tool.Package.Components.Where(id => id != tool.Id))
            {
                var sibling = await detection.ObserveAsync(component, environment, true, ct, force: true).ConfigureAwait(false);
                complete &= sibling.Verified;
                brokenMedia |= tool.Package.Id == "ffmpeg-distribution" && sibling.State is ToolState.NotRunnable or ToolState.NotInstalled;
            }
            if (complete && MeetsVersion(observed, minimumVersion)) throw new InvalidOperationException("This tool is already installed and runnable.");
        }
        if (observed.State is ToolState.AccessDenied or ToolState.Unknown)
            throw new InvalidOperationException("Installation could not be verified. Recheck before installing.");
        var package = tool.Package;
        CommandPlan? command = null;
        if (!preferPortable && !brokenMedia && package.Method == ToolInstallMethod.WinGet)
        {
            var manager = await detection.ObserveAsync("winget", "Windows", true, ct, force: true).ConfigureAwait(false);
            if (manager.Verified && manager.Result.Path is { } path)
                command = new(Guid.NewGuid(), path, new[] { "install", "--id", package.PackageId!, "--exact", "--source", "winget" }
                    .Concat(unattended ? ["--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity"] : []).ToArray(),
                    workingDirectory, "Windows", "Installing: " + tool.Name, "WinGet");
            else if (package.Id != "ffmpeg-distribution") throw new NotSupportedException("WinGet is unavailable. Use AI Setup Doctor or official installation instructions.");
        }
        else if (release is not null || package.Method == ToolInstallMethod.Npm)
        {
            foreach (var required in release is null ? package.Prerequisites : new[] { "node", "npm" })
            {
                var prerequisite = await detection.ObserveAsync(required, "Windows", true, ct, force: true).ConfigureAwait(false);
                if (!prerequisite.Verified) throw new NotSupportedException("Install and verify Node.js and npm in AI Setup Doctor before continuing.");
                if (required == "node" && (release?.MinimumNode ?? tool.MinimumNodeVersion) is { } minimum &&
                    (prerequisite.Result.Version is not { } version || DoctorToolProbe.CompareVersions(version, minimum) is null or < 0))
                    throw new NotSupportedException(UiText.Format("This tool requires Node.js {0} or newer.", minimum));
            }
            var npm = await detection.ObserveAsync("npm", "Windows", true, ct).ConfigureAwait(false);
            command = new(Guid.NewGuid(), npm.Result.Path!, release?.Arguments ?? ["install", "--global", package.PackageId!],
                release is null ? workingDirectory : Environment.SystemDirectory,
                "Windows", "Installing: " + tool.Name, "npm");
            if (release is not null)
                return new(tool, environment, "Global npm prefix", "https://registry.npmjs.org/" + release.Package, null,
                    command with { Verify = async token => Matches(await VerifyAsync(package, token, release), release) }, false, release, unattended);
        }
        if (command is not null)
            return new(tool, environment, package.Scope, tool.Website, null,
                command with { Verify = async token => Matches(await VerifyAsync(package, token).ConfigureAwait(false), null, minimumVersion) },
                false, Unattended: unattended, MinimumVersion: minimumVersion);
        if (package.Id != "ffmpeg-distribution") throw new NotSupportedException("Manual installation: use the official documentation.");
        if (!System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.Equals(System.Runtime.InteropServices.Architecture.X64))
            throw new NotSupportedException("The reviewed Gyan portable distribution supports Windows x64 only.");
        return new(tool, environment, "Current user · RTL Terminal managed tools", "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
            Path.Combine(root, package.Id), null, true, Unattended: unattended);
    }
    internal async Task<ToolInstallationResult> InstallAsync(ToolInstallationPlan plan, TerminalCommandHost host,
        IProgress<ToolOperationProgress>? progress, CancellationToken ct)
    {
        if (!ReferenceEquals(ToolRegistry.Find(plan.Tool.Id), plan.Tool) || plan.Environment != "Windows")
            throw new NotSupportedException("Untrusted installation plan.");
        ToolInstallationPolicy.RequireHelper(plan.Tool);
        DownloadIntegrity.NoLinks(root); Directory.CreateDirectory(root);
        var locks = Path.Combine(root, ".locks"); DownloadIntegrity.NoLinks(locks); Directory.CreateDirectory(locks);
        using var lease = await ArtifactCache.LockAsync(Path.Combine(locks, plan.Tool.Package.Id + ".lock"), ct).ConfigureAwait(false);
        plan.Release?.Validate(plan.Tool);
        var existing = await VerifyAsync(plan.Tool.Package, ct, plan.Release).ConfigureAwait(false);
        if (Matches(existing, plan.Release, plan.MinimumVersion))
            return new(true, false, 0, "Already installed · verified without reinstalling", existing);
        // A preview is not authority to execute stale or mutated command data.
        var refreshed = await PlanAsync(plan.Tool, plan.Environment, plan.Command?.WorkingDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ct, plan.Portable, plan.Release, plan.Unattended, plan.MinimumVersion).ConfigureAwait(false);
        if (refreshed.Command?.Command != plan.Command?.Command || refreshed.Source != plan.Source || refreshed.Destination != plan.Destination)
            throw new InvalidOperationException("The installation plan changed. Review it again before continuing.");
        CommandResult? commandResult = null; var cancelled = false;
        try
        {
            progress?.Report(new("Preparing"));
            if (plan.Portable) await InstallPortableAsync(plan, progress, ct).ConfigureAwait(false);
            else
            {
                if (plan.Command is null) throw new NotSupportedException("Missing installation command.");
                progress?.Report(new("Installing"));
                commandResult = await host(refreshed.Command!, ct).ConfigureAwait(false);
                cancelled = commandResult.Cancelled;
                if (!cancelled && commandResult.ExitCode == 0)
                    await Task.Run(DoctorToolProbe.RefreshWindowsProcessEnvironment, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { cancelled = true; }
        finally
        {
            // Generation invalidation also invalidates Skills' result cache. Active terminal environments are untouched.
            await detection.InvalidateAsync(plan.Tool.Package.Components, CancellationToken.None).ConfigureAwait(false);
        }
        progress?.Report(new("Verifying installation"));
        using var verification = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var components = await VerifyAsync(plan.Tool.Package, verification.Token, plan.Release).ConfigureAwait(false);
        var verified = !cancelled && (plan.Portable || commandResult?.ExitCode == 0) && Matches(components, plan.Release, plan.MinimumVersion);
        var message = cancelled ? "Cancelled. The package was rechecked; cancellation does not guarantee rollback." : verified ? "Installation verified" :
            "Verification required. Review the terminal output and executable paths; existing terminals may have an older PATH.";
        progress?.Report(new(cancelled ? "Cancelled" : verified ? "Completed" : "Verification required"));
        Trace.TraceInformation("Tool operation {0}: verified={1}; cancelled={2}", plan.Tool.Id, verified, cancelled);
        return new(verified, cancelled, plan.Portable ? 0 : commandResult?.ExitCode, message, components);
    }
    private static bool MeetsVersion(ToolObservation observation, string? minimum) => minimum is null ||
        observation.Result.Version is { } version && DoctorToolProbe.CompareVersions(version, minimum) is >= 0;

    private static bool Matches(ToolObservation[] components, ReviewedCli? release, string? minimum = null) => components.Length > 0 &&
        components.All(p => release is null ? p.Verified && p.Result.Version is not null :
            p.Result.Found && p.Result.Version == release.Version) && MeetsVersion(components[0], minimum);

    private async Task<ToolObservation[]> VerifyAsync(ToolPackage package, CancellationToken ct, ReviewedCli? release = null)
    {
        var results = new List<ToolObservation>();
        foreach (var component in package.Components)
        {
            var observation = await detection.ObserveAsync(component, "Windows", release is null, ct, force: true).ConfigureAwait(false);
            if (release is not null)
            {
                var version = await release.InstalledVersionAsync(observation.Result.Path, ct).ConfigureAwait(false);
                observation = observation with { Result = observation.Result with { Version = version } };
            }
            results.Add(observation);
        }
        return results.ToArray();
    }
    private sealed class ForwardProgress(IProgress<ToolOperationProgress>? progress) : IProgress<DownloadProgress>
    { public void Report(DownloadProgress value) => progress?.Report(new(value.Stage, value)); }
    private async Task InstallPortableAsync(ToolInstallationPlan plan, IProgress<ToolOperationProgress>? progress, CancellationToken ct)
    {
        if (plan.Tool.Package.Id != "ffmpeg-distribution" || plan.Source != "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip" || plan.Destination != Path.Combine(root, plan.Tool.Package.Id))
            throw new NotSupportedException("Unreviewed portable source or destination.");
        DownloadIntegrity.NoLinks(plan.Destination);
        // Install beside a damaged or user-owned directory. Publish it only after
        // verifying the download and extracting both executables.
        var target = Directory.Exists(plan.Destination) || File.Exists(plan.Destination)
            ? plan.Destination + "-" + Guid.NewGuid().ToString("N") : plan.Destination;
        using var downloads = downloadFactory();
        var policy = new DownloadPolicy("gyan-ffmpeg-essentials-v1", ["www.gyan.dev", "gyan.dev"], Redirects: 2);
        progress?.Report(new("Checking published checksum"));
        var sums = await downloads.GetBytesAsync(new(new(plan.Source + ".sha256"), policy, 16384), ct).ConfigureAwait(false);
        var hash = Encoding.ASCII.GetString(sums.Bytes).Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (hash is null || !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[A-Fa-f0-9]{64}$")) throw new DownloadException(DownloadErrorKind.Integrity, "Official checksum was not available.");
        var cache = new ArtifactCache(downloads, cacheDirectory);
        using var artifact = await cache.FetchAsync(new(new(plan.Source), policy, 256L * 1024 * 1024, Sha256: hash), "gyan-ffmpeg-essentials", hash,
            ct, new ForwardProgress(progress)).ConfigureAwait(false);
        progress?.Report(new("Extracting"));
        await PortableToolArchive.InstallAsync(artifact.Path, target, ["ffmpeg.exe", "ffprobe.exe"], ct).ConfigureAwait(false);
        progress?.Report(new("Publishing PATH"));
        publishPaths([Path.Combine(target, "bin", "ffmpeg.exe"), Path.Combine(target, "bin", "ffprobe.exe")]);
    }
}
