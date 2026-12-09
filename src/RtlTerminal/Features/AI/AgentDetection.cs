using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.AI;

internal interface IAgentProvider
{
    AgentDefinition Definition { get; }
    Task<AgentSnapshot> DetectAsync(string environment, string? customPath, CancellationToken cancellation);
}

internal static class AgentProcesses
{
    internal static readonly AsyncLocal<bool> LocalPreparation = new();
    internal static bool IsLocalPath(string path)
    {
        try { return path.Length > 2 && path[1] == ':' && new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }
    internal static string PowerShell => TerminalCommandEnvironment.PowerShell;
    internal static string EffectivePath => TerminalCommandEnvironment.EffectivePath;
    internal static IEnumerable<string> Find(string name)
    {
        foreach (var dir in EffectivePath.Split(';', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Take(256))
        foreach (var ext in new[] { ".exe", ".cmd", ".bat" })
        {
            string? path = null;
            try { var candidate = Path.Combine(dir.Trim().Trim('"'), name + ext); if (Path.IsPathFullyQualified(candidate) && (!LocalPreparation.Value || IsLocalPath(candidate)) && File.Exists(candidate)) path = Path.GetFullPath(candidate); }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { }
            if (path is not null) yield return path;
        }
    }
    internal static async Task<(int Code, string Text)> RunAsync(string executable, string[] arguments, CancellationToken ct)
    {
        if (NpmShimCommand.Resolve(executable) is { } npm)
            return await RunAsync(npm.Node, new[] { npm.Entry }.Concat(arguments).ToArray(), ct);
        Interlocked.Increment(ref AiActivity.Processes);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        start.WorkingDirectory = !LocalPreparation.Value || IsLocalPath(home) ? home : Environment.SystemDirectory;
        if (Path.GetExtension(executable).Equals(".cmd", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(executable).Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = PowerShell;
            var script = "& " + CommandPlan.Quote(executable) + " " + string.Join(" ", arguments.Select(CommandPlan.Quote)) + "; exit $LASTEXITCODE";
            start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-EncodedCommand"); start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        }
        else foreach (var arg in arguments) start.ArgumentList.Add(arg);
        start.Environment["PATH"] = EffectivePath;
        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(10));
        process.Start();
        if (LocalPreparation.Value)
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { System.Diagnostics.Trace.TraceWarning("AI probe priority: {0}", ex.GetType().Name); }
        async Task<string> Read(StreamReader reader)
        {
            var output = new StringBuilder(); var chars = new char[2048]; int count;
            while ((count = await reader.ReadAsync(chars.AsMemory(), timeout.Token)) != 0)
            { if (output.Length + count > 32768) throw new IOException("Agent output exceeded the safe limit."); output.Append(chars, 0, count); }
            return output.ToString();
        }
        var stdout = Read(process.StandardOutput); var stderr = Read(process.StandardError);
        try { await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token)); return (process.ExitCode, await stdout + await stderr); }
        finally { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
    }
}

internal sealed class LocalAgentProvider(AgentDefinition definition, string[]? searchPaths = null) : IAgentProvider
{
    public AgentDefinition Definition => definition;
    public async Task<AgentSnapshot> DetectAsync(string environment, string? customPath, CancellationToken cancellation)
    {
        Interlocked.Increment(ref AiActivity.Detections);
        if (environment != "Windows") return await DetectWsl(environment, cancellation);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirs = new[] { Path.Combine(home, ".local", "bin"), Path.Combine(home, ".bun", "bin"), Path.Combine(home, "scoop", "shims"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"), Path.Combine(home, ".opencode", "bin"), Path.Combine(home, ".mimocode", "bin"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin") };
        var candidates = (searchPaths ?? AgentProcesses.Find(definition.Command).Concat(dirs.SelectMany(d => new[] { ".exe", ".cmd" }.Select(ext => Path.Combine(d, definition.Command + ext)))))
            .Concat(customPath is null ? [] : new[] { customPath }).Where(p => !AgentProcesses.LocalPreparation.Value || AgentProcesses.IsLocalPath(p)).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(16).ToArray();
        var installs = new List<AgentInstallation>(); var errors = new List<string>();
        foreach (var path in candidates)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                var result = await AgentProcesses.RunAsync(path, ["--version"], cancellation);
                var version = Regex.Match(result.Text, @"\b\d+\.\d+\.\d+(?:[-+][\w.-]+)?\b").Value;
                var method = ReadMethod(path);
                var npmIdentity = ReadNpmIdentity(path);
                var packageVersion = version.Length == 0 && result.Code == 0 && npmIdentity is not null;
                if (packageVersion) version = npmIdentity!.Value.Version ?? "";
                var canUpdate = false;
                if (!AgentProcesses.LocalPreparation.Value && definition.Id == "mimo" && method == "Native" && result.Code == 0)
                {
                    var help = await AgentProcesses.RunAsync(path, ["upgrade", "--help"], cancellation);
                    canUpdate = help.Code == 0 && help.Text.Contains("upgrade", StringComparison.OrdinalIgnoreCase);
                }
                var doctor = !AgentProcesses.LocalPreparation.Value && result.Code == 0 && await AgentDoctor.ProbeAsync(definition, path, ["--help"], cancellation);
                installs.Add(new(path, version.Length > 0 ? version : null, method, result.Code == 0, canUpdate, npmIdentity?.Package, packageVersion, doctor));
                if (result.Code != 0) errors.Add("Version command failed: " + path);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { errors.Add("Version probe timed out: " + path); installs.Add(new(path, null, "Unknown", false)); }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { errors.Add(ex.GetType().Name + ": " + path); installs.Add(new(path, null, "Unknown", false)); }
        }
        return new(definition.Id, environment, installs.Any(i => i.Runnable) ? AgentState.Installed : installs.Count > 0 ? AgentState.Unknown : AgentState.NotInstalled,
            installs.ToArray(), DateTimeOffset.UtcNow, errors.Count == 0 ? null : string.Join("\n", errors));
    }
    private string ReadMethod(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var full = Path.GetFullPath(path);
        if (string.Equals(full, AgentRemoval.NativePath(definition.Id), StringComparison.OrdinalIgnoreCase)) return "Native";
        if (definition.Id == "claude")
        {
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages", "Anthropic.ClaudeCode_Microsoft.Winget.Source_8wekyb3d8bbwe");
            if (full.StartsWith(winget + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).Equals("claude.exe", StringComparison.OrdinalIgnoreCase)) return "WinGet";
            if (full.Equals(Path.Combine(home, ".local", "bin", "claude.exe"), StringComparison.OrdinalIgnoreCase)) return "Native";
        }
        if (definition.Id == "mimo" && full.Equals(Path.Combine(home, ".mimocode", "bin", "mimo.exe"), StringComparison.OrdinalIgnoreCase)) return "Native";
        // A neighboring manifest alone does not prove a shim belongs to npm. Check both.
        if (definition.Id == "antigravity" && string.Equals(Path.GetFullPath(path), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe"), StringComparison.OrdinalIgnoreCase)) return "Native";
        return ReadNpmIdentity(path) is not null ? "npm" : "Unknown";
    }
    private (string Package, string? Version)? ReadNpmIdentity(string path)
    {
        if (!Path.GetExtension(path).Equals(".cmd", StringComparison.OrdinalIgnoreCase)) return null;
        var packages = definition.Id == "opencode" ? new[] { "@opencode/cli", "opencode-ai" } : definition.Package is { } package ? new[] { package } : Array.Empty<string>();
        try
        {
            if (new FileInfo(path).Length > 32768) return null;
            var shim = File.ReadAllText(path).Replace('\\', '/');
            foreach (var id in packages)
            {
                var manifest = Path.Combine(Path.GetDirectoryName(path)!, "node_modules", id.Replace('/', Path.DirectorySeparatorChar), "package.json");
                if (!File.Exists(manifest) || new FileInfo(manifest).Length > 131072) continue;
                using var json = JsonDocument.Parse(File.ReadAllText(manifest));
                if (json.RootElement.GetProperty("name").GetString() == id && shim.Contains("node_modules/" + id + "/", StringComparison.Ordinal))
                    {
                    var value = json.RootElement.TryGetProperty("version", out var version) ? version.GetString() : null;
                    return (id, value is { Length: < 80 } && Regex.IsMatch(value, @"^\d+\.\d+\.\d+(?:[-+][\w.-]+)?$") ? value : null);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or UnauthorizedAccessException or InvalidOperationException)
        { System.Diagnostics.Trace.TraceWarning("AI installation provenance: {0}", ex.GetType().Name); }
        return null;
    }
    private async Task<AgentSnapshot> DetectWsl(string distro, CancellationToken ct)
    {
        var wsl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
        var command = await AgentProcesses.RunAsync(wsl, ["--distribution", distro, "--exec", "sh", "-lc", "command -v " + definition.Command + " || printf '__RTL_NOT_INSTALLED__'"], ct);
        var path = command.Text.Trim();
        if (command.Code == 0 && path == "__RTL_NOT_INSTALLED__") return new(definition.Id, distro, AgentState.NotInstalled, [], DateTimeOffset.UtcNow);
        if (command.Code != 0 || !path.StartsWith('/') || path.Any(char.IsControl))
            return new(definition.Id, distro, AgentState.Unknown, [], DateTimeOffset.UtcNow, "WSL could not identify the executable; the distribution may be unavailable.");
        var version = await AgentProcesses.RunAsync(wsl, ["--distribution", distro, "--exec", path, "--version"], ct);
        var match = Regex.Match(version.Text, @"\b\d+\.\d+\.\d+\b");
        var doctor = version.Code == 0 && await AgentDoctor.ProbeAsync(definition, wsl, ["--distribution", distro, "--exec", path, "--help"], ct);
        return new(definition.Id, distro, version.Code == 0 ? AgentState.Installed : AgentState.Unknown,
            [new(path, match.Success ? match.Value : null, "Unknown", version.Code == 0, DoctorSupported: doctor)], DateTimeOffset.UtcNow);
    }
}
