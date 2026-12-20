using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using RtlTerminal.Proxy;

namespace RtlTerminal.AI;

internal enum DirectoryAccessState { Exists, Missing, AccessDenied, Unknown }

internal sealed record DoctorToolProbeResult(
    string ToolId,
    string DisplayName,
    string Environment,
    bool Found,
    bool Runnable,
    string? Path,
    string? Version,
    string[] AllPaths,
    bool TimedOut = false,
    string? Error = null,
    bool? MeetsMinimumVersion = null,
    bool AccessDenied = false,
    string[]? AccessDeniedPaths = null,
    string? BrokenFirstPath = null,
    string? BrokenFirstError = null);

internal sealed record PathAnalysisResult(
    bool ProcessPathStale,
    string[] MissingFromProcessPath,
    string[] NonExistentEntries,
    string[] UnverifiedEntries,
    string[] AccessDeniedEntries,
    (string Tool, string[] Paths)[] ShadowedTools,
    (string AgentId, string AgentName, string Path, string Directory)[] MissingAgentBinDirs);

internal sealed record EnvironmentRefreshOutcome(
    bool Changed,
    int AddedPathEntries,
    string[] UpdatedVariables,
    string Summary);

internal sealed class DoctorToolProbe
{
    internal const string MissingDllError = "Required DLLs are missing. Reinstall the complete distribution; copying the executable alone is insufficient.";
    private readonly Func<string, string[], string, CancellationToken, Task<(int Code, string Text, bool TimedOut)>> runner;
    private readonly Func<string?> processPathProvider;
    private readonly Func<string?> effectivePathProvider;
    private readonly bool includeStandardDirectories;
    private readonly Func<string, DirectoryAccessState> directoryProbe;
    private readonly bool useSharedCache;
    private readonly Func<string, string[]>? toolDirectories;

    internal DoctorToolProbe(
        Func<string, string[], string, CancellationToken, Task<(int Code, string Text, bool TimedOut)>>? runner = null,
        Func<string?>? processPathProvider = null,
        Func<string?>? effectivePathProvider = null,
        bool includeStandardDirectories = true,
        Func<string, DirectoryAccessState>? directoryProbe = null, bool useSharedCache = true,
        Func<string, string[]>? toolDirectories = null)
    {
        this.runner = runner ?? RunProcessBoundedAsync;
        this.processPathProvider = processPathProvider ?? (() => Environment.GetEnvironmentVariable("PATH"));
        this.effectivePathProvider = effectivePathProvider ?? (() => TerminalCommandEnvironment.EffectivePath);
        this.includeStandardDirectories = includeStandardDirectories;
        this.directoryProbe = directoryProbe ?? ProbeDirectoryState;
        this.toolDirectories = toolDirectories;
        this.useSharedCache = useSharedCache && runner is null && processPathProvider is null && effectivePathProvider is null && directoryProbe is null && toolDirectories is null;
    }

    internal static async Task<(int Code, string Text, bool TimedOut)> RunProcessBoundedAsync(
        string executable, string[] arguments, string workingDirectory, CancellationToken ct)
    {
        Interlocked.Increment(ref AiActivity.Processes);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Directory.Exists(workingDirectory) ? workingDirectory : Environment.SystemDirectory
        };
        if (Path.GetExtension(executable).Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(executable).Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = TerminalCommandEnvironment.PowerShell;
            var script = "& " + CommandPlan.Quote(executable) + " " + string.Join(" ", arguments.Select(CommandPlan.Quote)) + "; exit $LASTEXITCODE";
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-EncodedCommand");
            start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        }
        else
        {
            foreach (var arg in arguments) start.ArgumentList.Add(arg);
        }
        start.Environment["PATH"] = TerminalCommandEnvironment.EffectivePath;
        start.Environment["COREPACK_ENABLE_NETWORK"] = "0";
        start.Environment["npm_config_offline"] = "true";
        start.Environment["UV_OFFLINE"] = "1";
        start.Environment["PIP_NO_INDEX"] = "1";

        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        ProbeProcessLaunch.Start(process);

        static async Task<string> ReadAsync(StreamReader reader, CancellationToken token)
        {
            var sb = new StringBuilder();
            var buf = new char[2048];
            int count;
            while ((count = await reader.ReadAsync(buf.AsMemory(), token).ConfigureAwait(false)) != 0)
            {
                if (sb.Length + count > 32768) break;
                sb.Append(buf, 0, count);
            }
            return sb.ToString();
        }

        var stdout = ReadAsync(process.StandardOutput, timeout.Token);
        var stderr = ReadAsync(process.StandardError, timeout.Token);
        try
        {
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
            return (process.ExitCode, await stdout + await stderr, false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return (-1, "", true);
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }
    }

    internal Task<DoctorToolProbeResult> ProbeAsync(string toolId, string environment, bool runProcessProbe, string? minimumVersion, CancellationToken ct, bool force = false) =>
        useSharedCache ? Tools.ToolDetectionService.Shared.ProbeAsync(toolId, environment, runProcessProbe, minimumVersion, ct, force) :
            ProbeCoreAsync(toolId, environment, runProcessProbe, minimumVersion, ct);

    private async Task<DoctorToolProbeResult> ProbeCoreAsync(
        string toolId,
        string environment,
        bool runProcessProbe,
        string? minimumVersion,
        CancellationToken ct)
    {
        var normalized = toolId.ToLowerInvariant();
        if (!Regex.IsMatch(normalized, "^[a-z0-9._-]{1,64}$", RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid tool identifier.");
        if (environment != "Windows")
            return await ProbeWslToolAsync(normalized, environment, runProcessProbe, minimumVersion, ct).ConfigureAwait(false);

        var (displayName, paths, versionArgs, deniedPaths) = FindWindowsToolCandidates(normalized);
        if (paths.Length == 0)
        {
            if (deniedPaths.Length > 0)
            {
                return new(normalized, displayName, environment, false, false, null, null, [],
                    Error: "Access denied while checking: " + string.Join(", ", deniedPaths),
                    AccessDenied: true, AccessDeniedPaths: deniedPaths);
            }
            return new(normalized, displayName, environment, false, false, null, null, []);
        }

        var primary = paths[0];
        if (!runProcessProbe)
        {
            var primaryState = ProbeFileAccess(primary);
            if (primaryState == DirectoryAccessState.AccessDenied)
                return new(normalized, displayName, environment, true, false, primary, null, paths,
                    Error: "Access denied to executable: " + primary,
                    AccessDenied: true, AccessDeniedPaths: [primary, .. deniedPaths]);
            return new(normalized, displayName, environment, true, true, primary, null, paths,
                AccessDeniedPaths: deniedPaths.Length > 0 ? deniedPaths : null);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        DoctorToolProbeResult? firstFailure = null;
        foreach (var candidate in paths.Take(8))
        {
            var result = await InspectAsync(candidate).ConfigureAwait(false);
            if (result.Runnable)
                return firstFailure is { TimedOut: false, AccessDenied: false, Error: { } error }
                    ? result with { BrokenFirstPath = firstFailure.Path, BrokenFirstError = error }
                    : result;
            firstFailure ??= result;
        }
        return firstFailure!;

        async Task<DoctorToolProbeResult> InspectAsync(string executable)
        {
        try
        {
            var (code, text, timedOut) = await runner(executable, versionArgs, home, ct).ConfigureAwait(false);
            if (timedOut)
                return new(normalized, displayName, environment, true, false, executable, null, paths, TimedOut: true, Error: "Probe timed out.",
                    AccessDeniedPaths: deniedPaths.Length > 0 ? deniedPaths : null);
            var ver = versionArgs.Any(a => a is "--help" or "-h") ? null : ExtractVersion(text);
            var runnable = code == 0;
            bool? meets = minimumVersion is not null && ver is not null ? CompareVersions(ver, minimumVersion) is >= 0 : null;
            return new(normalized, displayName, environment, true, runnable, executable, ver, paths,
                Error: runnable ? null : unchecked((uint)code) == 0xC0000135u
                    ? MissingDllError
                    : $"Exited with code {code}.", MeetsMinimumVersion: meets,
                AccessDeniedPaths: deniedPaths.Length > 0 ? deniedPaths : null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception { NativeErrorCode: 5 })
        {
            return new(normalized, displayName, environment, true, false, executable, null, paths,
                Error: "Access denied: " + ex.Message, AccessDenied: true, AccessDeniedPaths: [executable, .. deniedPaths]);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            return new(normalized, displayName, environment, true, false, executable, null, paths, Error: ex.GetType().Name + ": " + ex.Message);
        }
        }
    }

    private async Task<DoctorToolProbeResult> ProbeWslToolAsync(
        string toolId,
        string distro,
        bool runProcessProbe,
        string? minimumVersion,
        CancellationToken ct)
    {
        var displayName = DisplayNameFor(toolId);
        if (!WslProfiles.IsAvailable)
            return new(toolId, displayName, distro, false, false, null, null, [], Error: "wsl.exe is not available.");
        if (!runProcessProbe)
            return new(toolId, displayName, distro, false, false, null, null, [], Error: "WSL execution skipped in Quick Scan.");

        var commandName = toolId switch
        {
            "python" => "python3",
            "gitbash" => "bash",
            "pwsh" => "pwsh",
            _ => Tools.ToolRegistry.Find(toolId)?.Executables[0] ?? toolId
        };
        var wsl = WslProfiles.Executable;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            var locate = await runner(wsl, ["--distribution", distro, "--exec", "sh", "-lc", $"command -v {commandName} || ( [ '{toolId}' = 'python' ] && command -v python ) || printf '__RTL_MISSING__'"], home, ct).ConfigureAwait(false);
            if (locate.TimedOut)
                return new(toolId, displayName, distro, false, false, null, null, [], TimedOut: true, Error: "WSL tool lookup timed out.");
            var path = locate.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
            if (locate.Code != 0 || path == "__RTL_MISSING__" || !path.StartsWith('/') || path.Any(char.IsControl))
                return new(toolId, displayName, distro, false, false, null, null, []);

            var verArgs = new[] { "--distribution", distro, "--exec", path }
                .Concat(Tools.ToolRegistry.Find(toolId)?.VersionArguments ?? ["--version"]).ToArray();
            var verProbe = await runner(wsl, verArgs, home, ct).ConfigureAwait(false);
            if (verProbe.TimedOut)
                return new(toolId, displayName, distro, true, false, path, null, [path], TimedOut: true, Error: "Version probe timed out.");
            var ver = (Tools.ToolRegistry.Find(toolId)?.VersionArguments ?? []).Any(a => a is "--help" or "-h") ? null : ExtractVersion(verProbe.Text);
            var runnable = verProbe.Code == 0;
            bool? meets = minimumVersion is not null && ver is not null ? CompareVersions(ver, minimumVersion) is >= 0 : null;
            return new(toolId, displayName, distro, true, runnable, path, ver, [path],
                Error: runnable ? null : $"Exited with code {verProbe.Code}.", MeetsMinimumVersion: meets);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return new(toolId, displayName, distro, false, false, null, null, [], Error: ex.GetType().Name);
        }
    }

    internal (string DisplayName, string[] Paths, string[] VersionArgs, string[] DeniedPaths) FindWindowsToolCandidates(string toolId)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var prog = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var prog86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var system = Environment.SystemDirectory;
        var definition = Tools.ToolRegistry.Find(toolId);

        string[] extraDirs = toolId switch
        {
            "node" => [Path.Combine(prog, "nodejs"), Path.Combine(prog86, "nodejs"), Path.Combine(local, "Programs", "nodejs"), Path.Combine(home, "scoop", "shims")],
            "npm" => [Path.Combine(prog, "nodejs"), Path.Combine(appData, "npm"), Path.Combine(home, "scoop", "shims")],
            "bun" => BunDirectories(home, local, appData),
            "ffmpeg" or "ffprobe" => [Path.Combine(local, "Microsoft", "WinGet", "Links"), Path.Combine(prog, "WinGet", "Links"), Path.Combine(prog, "ffmpeg", "bin"), Path.Combine(home, "scoop", "apps", "ffmpeg", "current", "bin"), Path.Combine(home, "scoop", "shims")],
            "magick" or "imagemagick" => includeStandardDirectories ? ImageMagickDirectories(prog, local, home) : [],
            "python" => [Path.Combine(local, "Programs", "Python", "Python313"), Path.Combine(local, "Programs", "Python", "Python312"), Path.Combine(local, "Programs", "Python", "Python311"), Path.Combine(home, "scoop", "shims")],
            "git" => [Path.Combine(prog, "Git", "cmd"), Path.Combine(prog, "Git", "bin"), Path.Combine(local, "Programs", "Git", "cmd"), Path.Combine(home, "scoop", "shims")],
            "winget" => [Path.Combine(local, "Microsoft", "WindowsApps")],
            "scoop" => [Path.Combine(home, "scoop", "shims")],
            "choco" => [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin")],
            "cmd" => [system],
            "powershell" => [Path.Combine(system, "WindowsPowerShell", "v1.0")],
            "curl" => [system],
            _ => toolDirectories?.Invoke(toolId) ?? Tools.CppToolLocations.Directories(toolId, prog, prog86, local, home, Path.GetPathRoot(system)!)
        };
        if (definition is not null)
            extraDirs = [.. extraDirs, Path.Combine(local, "RtlTerminal", "Tools", definition.Package.Id, "bin"),
                Path.Combine(local, "Microsoft", "WinGet", "Links"), Path.Combine(home, "scoop", "shims"),
                Path.Combine(appData, "npm"), Path.Combine(home, ".local", "bin"),
                .. definition.Id switch { "7zip" => new[] { Path.Combine(prog, "7-Zip") }, "libreoffice" => new[] { Path.Combine(prog, "LibreOffice", "program") }, _ => Array.Empty<string>() }];

        if (toolId == "pwsh")
        {
            var pwsh = ShellProfiles.FindPowerShell7();
            var (list, denied) = FindInPathAndExtras("pwsh", [".exe"], extraDirs);
            if (pwsh is not null && !list.Contains(pwsh, StringComparer.OrdinalIgnoreCase))
                list = [pwsh, .. list];
            return ("PowerShell 7", list, ["--version"], denied);
        }
        if (toolId == "gitbash")
        {
            var bash = ShellProfiles.FindGitBash();
            return ("Git Bash", bash is not null ? [bash] : [], ["--version"], []);
        }
        if (toolId == "wsl")
        {
            return ("WSL", WslProfiles.IsAvailable ? [WslProfiles.Executable] : [], ["--status"], []);
        }
        if (toolId == "powershell")
        {
            var (list, denied) = FindInPathAndExtras("powershell", [".exe"], extraDirs);
            return ("Windows PowerShell", list, ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"], denied);
        }
        if (toolId == "cmd")
        {
            var (list, denied) = FindInPathAndExtras("cmd", [".exe"], extraDirs);
            return ("Command Prompt (CMD)", list, ["/c", "ver"], denied);
        }
        if (toolId == "python")
        {
            var (pyList, pyDenied) = FindInPathAndExtras("python", [".exe"], extraDirs);
            var (launcherList, launcherDenied) = FindInPathAndExtras("py", [".exe"], extraDirs);
            var list = pyList
                .Concat(launcherList)
                .Where(p => !IsWindowsAppsStoreAlias(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return ("Python", list, ["--version"], pyDenied.Concat(launcherDenied).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }

        if (definition is not null)
        {
            var extensions = definition.Id == "libreoffice" ? new[] { ".com", ".exe" } : new[] { ".exe", ".cmd", ".bat" };
            var all = definition.Executables.Select(command => FindInPathAndExtras(command, extensions, extraDirs)).ToArray();
            // Packaged applications such as ImageMagick expose valid zero-byte App Execution
            // Aliases. Only Python's Store acquisition stubs are excluded above; a registered
            // tool still needs its bounded version probe before it is considered runnable.
            return (definition.Name, all.SelectMany(p => p.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                definition.VersionArguments, all.SelectMany(p => p.DeniedPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }
        var (name, cmd, exts, args) = toolId switch
        {
            "node" => ("Node.js", "node", new[] { ".exe" }, new[] { "--version" }),
            "npm" => ("npm", "npm", new[] { ".cmd", ".exe", ".bat" }, new[] { "--version" }),
            "bun" => ("Bun", "bun", new[] { ".exe", ".cmd", ".bat" }, new[] { "--version" }),
            "git" => ("Git", "git", new[] { ".exe" }, new[] { "--version" }),
            "winget" => ("WinGet", "winget", new[] { ".exe" }, new[] { "--version" }),
            "scoop" => ("Scoop", "scoop", new[] { ".cmd", ".ps1", ".exe" }, new[] { "--version" }),
            "choco" => ("Chocolatey", "choco", new[] { ".exe", ".cmd" }, new[] { "--version" }),
            "curl" => ("curl", "curl", new[] { ".exe" }, new[] { "--version" }),
            "ffmpeg" => ("FFmpeg", "ffmpeg", new[] { ".exe" }, new[] { "-version" }),
            "ffprobe" => ("FFprobe", "ffprobe", new[] { ".exe" }, new[] { "-version" }),
            "magick" => ("ImageMagick", "magick", new[] { ".exe" }, new[] { "-version" }),
            _ => (DisplayNameFor(toolId), toolId, new[] { ".exe", ".cmd", ".bat" }, new[] { "--version" })
        };

        var (found, foundDenied) = FindInPathAndExtras(cmd, exts, extraDirs);
        if (toolId == "scoop")
            found = found.Where(p => !p.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || File.Exists(p)).ToArray();
        return (name, found, args, foundDenied);
    }

    private static string[] ImageMagickDirectories(string programFiles, string local, string home)
    {
        var paths = new List<string> { Path.Combine(local, "Microsoft", "WinGet", "Links"), Path.Combine(programFiles, "WinGet", "Links"), Path.Combine(home, "scoop", "shims") };
        try { paths.AddRange(Directory.EnumerateDirectories(programFiles, "ImageMagick-*", SearchOption.TopDirectoryOnly).Take(16)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning("ImageMagick installation paths: {0}", ex.GetType().Name); }
        return paths.ToArray();
    }

    private static string[] BunDirectories(string home, string local, string appData)
    {
        var directories = new List<string>
        {
            Path.Combine(home, ".bun", "bin"), Path.Combine(home, "scoop", "shims"),
            Path.Combine(local, "Microsoft", "WinGet", "Links"),
            Path.Combine(appData, "npm"), Path.Combine(appData, "npm", "node_modules", "bun", "bin")
        };
        foreach (var scope in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            var install = Environment.GetEnvironmentVariable("BUN_INSTALL", scope);
            if (!string.IsNullOrWhiteSpace(install))
            {
                install = Environment.ExpandEnvironmentVariables(install.Trim().Trim('"'));
                if (Path.IsPathFullyQualified(install)) directories.Add(Path.Combine(install, "bin"));
            }
        }
        return directories.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private (string[] Paths, string[] DeniedPaths) FindInPathAndExtras(string command, string[] extensions, string[] extraDirs)
    {
        var dirs = SplitPath(effectivePathProvider())
            .Concat(includeStandardDirectories ? extraDirs : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(256);
        var results = new List<string>();
        var denied = new List<string>();
        foreach (var dir in dirs)
        {
            if (directoryProbe(dir) == DirectoryAccessState.AccessDenied)
            {
                if (!denied.Contains(dir, StringComparer.OrdinalIgnoreCase))
                    denied.Add(dir);
                continue;
            }
            foreach (var ext in extensions)
            {
                try
                {
                    var candidate = Path.Combine(dir, command + ext);
                    if (!Path.IsPathFullyQualified(candidate)) continue;
                    var access = ProbeFileAccess(candidate);
                    if (access == DirectoryAccessState.AccessDenied)
                    {
                        if (!denied.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                            denied.Add(candidate);
                        continue;
                    }
                    if (access == DirectoryAccessState.Exists)
                    {
                        var full = Path.GetFullPath(candidate);
                        if (!results.Contains(full, StringComparer.OrdinalIgnoreCase))
                            results.Add(full);
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    if (!denied.Contains(dir, StringComparer.OrdinalIgnoreCase))
                        denied.Add(dir);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException) { }
            }
        }
        return (results.ToArray(), denied.ToArray());
    }

    internal static bool IsWindowsAppsStoreAlias(string path)
    {
        if (!path.Contains(@"\Microsoft\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return false;
        try { return new FileInfo(path).Length == 0; }
        catch { return false; }
    }

    internal static string[] SplitPath(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')))
                .Where(p => p.Length > 0)
                .ToArray();

    internal PathAnalysisResult AnalyzeWindowsPath(IReadOnlyDictionary<string, AgentSnapshot> snapshots)
    {
        var processDirs = SplitPath(processPathProvider());
        var machineDirs = SplitPath(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        var userDirs = SplitPath(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
        var persisted = machineDirs.Concat(userDirs).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var processSet = new HashSet<string>(processDirs.Select(d => d.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);

        var missingFromProcess = new List<string>();
        var nonExistent = new List<string>();
        var accessDenied = new List<string>();
        var unverified = new List<string>();

        foreach (var d in persisted)
        {
            if (!Path.IsPathFullyQualified(d)) continue;
            if (!processSet.Contains(d.TrimEnd('\\')) && directoryProbe(d) == DirectoryAccessState.Exists)
                missingFromProcess.Add(d);
        }

        foreach (var d in processDirs.Concat(persisted).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Path.IsPathFullyQualified(d)) continue;
            var state = directoryProbe(d);
            if (state == DirectoryAccessState.AccessDenied)
                accessDenied.Add(d);
            else if (state == DirectoryAccessState.Unknown)
                unverified.Add(d);
            else if (state == DirectoryAccessState.Missing)
                nonExistent.Add(d);
        }

        var shadowed = new List<(string Tool, string[] Paths)>();
        foreach (var (label, cmd, exts) in new[]
        {
            ("node", "node", new[] { ".exe" }),
            ("npm", "npm", new[] { ".cmd", ".exe" }),
            ("git", "git", new[] { ".exe" }),
            ("codex", "codex", new[] { ".cmd", ".exe" }),
            ("claude", "claude", new[] { ".exe", ".cmd" }),
            ("opencode", "opencode", new[] { ".exe", ".cmd" }),
            ("agy", "agy", new[] { ".exe", ".cmd" }),
            ("mimo", "mimo", new[] { ".exe", ".cmd" })
        })
        {
            var (hits, _) = FindInPathAndExtras(cmd, exts, []);
            var distinctDirs = hits.Select(p => Path.GetDirectoryName(p) ?? "").Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (hits.Length > 1 && distinctDirs > 1)
                shadowed.Add((label, hits));
        }

        var missingAgentDirs = new List<(string, string, string, string)>();
        foreach (var def in AgentCatalog.All)
        {
            if (!snapshots.TryGetValue(def.Id, out var snap)) continue;
            foreach (var inst in snap.Installations.Where(i => i.Runnable))
            {
                var dir = Path.GetDirectoryName(inst.Path);
                if (string.IsNullOrEmpty(dir)) continue;
                var inEffective = persisted.Any(d => string.Equals(d.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                if (!inEffective)
                    missingAgentDirs.Add((def.Id, def.Name, inst.Path, dir));
            }
        }

        return new(
            missingFromProcess.Count > 0,
            missingFromProcess.ToArray(),
            nonExistent.ToArray(),
            unverified.ToArray(),
            accessDenied.ToArray(),
            shadowed.ToArray(),
            missingAgentDirs.ToArray());
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFileAttributesW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFileAttributesW(string lpFileName);

    private const int InvalidFileAttributes = -1;
    private const int FileAttributeDirectory = 0x10;
    private const int FileAttributeReparsePoint = 0x400;
    private const int ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32;
    private const int ErrorPrivilegeNotHeld = 1314;

    private static bool IsAccessError(int win32Error) =>
        win32Error is ErrorAccessDenied or ErrorPrivilegeNotHeld or ErrorSharingViolation;

    internal static DirectoryAccessState ProbeFileAccess(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return DirectoryAccessState.Missing;
        var attrs = GetFileAttributesW(path);
        if (attrs != InvalidFileAttributes)
            return (attrs & FileAttributeDirectory) == 0 ? DirectoryAccessState.Exists : DirectoryAccessState.Missing;
        return IsAccessError(Marshal.GetLastPInvokeError()) ? DirectoryAccessState.AccessDenied : DirectoryAccessState.Missing;
    }

    internal static DirectoryAccessState ProbeDirectoryState(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return DirectoryAccessState.Unknown;
        try
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(path) || path.Contains('%')) return DirectoryAccessState.Unknown;
            // Do not label disconnected/removable/network storage as obsolete.
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return DirectoryAccessState.Unknown;
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root)) return DirectoryAccessState.Unknown;
            var drive = new DriveInfo(root);
            if (drive.DriveType == DriveType.Network || !drive.IsReady) return DirectoryAccessState.Unknown;
            var attrs = GetFileAttributesW(Path.TrimEndingDirectorySeparator(path));
            if (attrs != InvalidFileAttributes)
                // Windows resolves intermediate junctions itself. Resolving every
                // reparse tag as a symlink can misclassify valid cloud folders.
                return (attrs & FileAttributeDirectory) != 0 ? DirectoryAccessState.Exists : DirectoryAccessState.Missing;
            return ClassifyDirectoryError(Marshal.GetLastPInvokeError());
        }
        catch (UnauthorizedAccessException) { return DirectoryAccessState.AccessDenied; }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        { return DirectoryAccessState.Unknown; }
    }

    internal static DirectoryAccessState ClassifyDirectoryError(int error) =>
        IsAccessError(error) ? DirectoryAccessState.AccessDenied :
        error is 2 or 3 ? DirectoryAccessState.Missing : DirectoryAccessState.Unknown;

    internal static bool DirectoryActuallyExists(string path) =>
        ProbeDirectoryState(path) == DirectoryAccessState.Exists;

    internal static EnvironmentRefreshOutcome RefreshWindowsProcessEnvironment()
    {
        var beforePath = Environment.GetEnvironmentVariable("PATH") ?? "";
        var beforeDirs = SplitPath(beforePath);
        var beforeSet = new HashSet<string>(beforeDirs.Select(d => d.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);

        var machineDirs = SplitPath(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        var userDirs = SplitPath(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
        var merged = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDir(string d)
        {
            var norm = d.TrimEnd('\\');
            if (norm.Length > 0 && seen.Add(norm)) merged.Add(d);
        }

        // Preserve any custom session/virtualenv prefix paths that existed in process PATH ahead of system PATH,
        // while incorporating newly installed Machine and User directories cleanly.
        foreach (var d in beforeDirs)
            if (!machineDirs.Contains(d, StringComparer.OrdinalIgnoreCase) && !userDirs.Contains(d, StringComparer.OrdinalIgnoreCase))
                AddDir(d);
        foreach (var d in machineDirs) AddDir(d);
        foreach (var d in userDirs) AddDir(d);

        var newPath = string.Join(";", merged);
        var addedCount = merged.Count(d => !beforeSet.Contains(d.TrimEnd('\\')));
        var updated = new List<string>();

        if (!string.Equals(beforePath, newPath, StringComparison.Ordinal))
        {
            Environment.SetEnvironmentVariable("PATH", newPath, EnvironmentVariableTarget.Process);
            updated.Add("PATH");
        }

        foreach (var name in EnvironmentProxyProvider.Variables)
        {
            var target = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);
            var current = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process);
            if (!string.Equals(current, target, StringComparison.Ordinal))
            {
                Environment.SetEnvironmentVariable(name, target, EnvironmentVariableTarget.Process);
                updated.Add(name);
            }
        }

        ShellProfiles.ResetSearch();
        var changed = updated.Count > 0;
        var summary = changed
            ? $"Updated process environment ({string.Join(", ", updated)}). Added {addedCount} PATH directories for new terminals and Doctor/Agent launches without closing active sessions."
            : "Process environment already matches User and Machine settings.";
        return new(changed, addedCount, updated.ToArray(), summary);
    }

    internal static string? ExtractVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // The 'v' in Node/WinGet output is a word character. A leading \b
        // before digits therefore skipped the major version (v24.14.0 -> 14.0).
        // Do not start a match inside another version, and retain four-part
        // PowerShell versions while recognizing Git's .windows suffix.
        var m = Regex.Match(text,
            @"(?<![\w.])[vV]?(\d+\.\d+(?:\.\d+){0,2}(?:[-+][\w.-]+)?)(?=\.windows\.\d+(?:\s|$)|(?![\w.]))",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return m.Success ? m.Groups[1].Value : null;
    }

    internal static int? CompareVersions(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return null;
        static string Normalize(string v)
        {
            var core = v.Split('+', 2)[0].Split('-', 2)[0];
            var parts = core.Split('.');
            return parts.Length == 2 ? core + ".0" : core;
        }
        if (AgentUpdates.Compare(Normalize(left), Normalize(right)) is { } cmp) return cmp;
        return Version.TryParse(Normalize(left), out var a) && Version.TryParse(Normalize(right), out var b) ? a.CompareTo(b) : null;
    }

    internal static string DisplayNameFor(string toolId) => toolId.ToLowerInvariant() switch
    {
        "node" => "Node.js",
        "npm" => "npm",
        "bun" => "Bun",
        "python" => "Python",
        "git" => "Git",
        "winget" => "WinGet",
        "scoop" => "Scoop",
        "choco" => "Chocolatey",
        "pwsh" => "PowerShell 7",
        "gitbash" => "Git Bash",
        "wsl" => "WSL",
        "cmd" => "Command Prompt (CMD)",
        "powershell" => "Windows PowerShell",
        _ => toolId
    };
}
