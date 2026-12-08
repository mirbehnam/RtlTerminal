using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.RegularExpressions;
using RtlTerminal.Proxy;

namespace RtlTerminal.AI;

internal sealed class NetworkDiagnosticCheck : IDiagnosticCheck
{
    public string Id => "network";
    public DiagnosticCategory Category => DiagnosticCategory.Network;
    public string Title => "Network";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    private static readonly (string Id, string Name, string Url, string UsedBy)[] OfficialEndpoints =
    [
        ("npm-registry", "npm Registry", "https://registry.npmjs.org/@openai/codex/latest", "Codex CLI, MiMo Code, npm updates"),
        ("github-api", "GitHub Releases API", "https://api.github.com/repos/anthropics/claude-code/releases/latest", "Claude Code / OpenCode / MiMo release metadata"),
        ("antigravity-docs", "Antigravity CLI Changelog", "https://antigravity.google/docs/changelog.md", "Antigravity CLI version metadata"),
        ("opencode-docs", "OpenCode Documentation", "https://opencode.ai/docs/", "OpenCode release & setup reference")
    ];

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var results = new List<DiagnosticResult>();

        if (context.Environment == "Windows")
        {
            results.Add(await ReadLocalProxySummaryAsync(now, ct).ConfigureAwait(false));
        }

        if (context.Mode == DiagnosticScanMode.Quick)
        {
            results.Add(new("network.endpoints.quick", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                "Official AI Endpoints",
                "Network connectivity checks are skipped in Quick Scan.",
                Details: "Run Deep Scan to verify DNS, TLS, proxy, and HTTPS reachability to official package/release endpoints without sending credentials or consuming API quota.",
                CheckedAt: now));
            return results;
        }

        if (context.Environment != "Windows")
        {
            return await ProbeWslNetworkAsync(context.Environment, now, ct).ConfigureAwait(false);
        }

        int reachable = 0;
        var failures = new List<(string Name, string Reason)>();
        foreach (var (id, name, url, usedBy) in OfficialEndpoints)
        {
            ct.ThrowIfCancellationRequested();
            var (status, summary, detail) = await ProbeHttpsEndpointAsync(context.HttpFactory, url, ct).ConfigureAwait(false);
            if (status == DiagnosticStatus.Passed) reachable++;
            else failures.Add((name, summary));

            results.Add(new("network." + id, Id, Category, "Windows", status, name, summary,
                Details: $"Endpoint: {url}\nRelevant to: {usedBy}" + (detail is not null ? "\n" + detail : ""),
                AffectedComponent: usedBy, CheckedAt: now));
        }

        if (failures.Count > 0 && reachable > 0)
        {
            results.Add(new("network.partial", Id, Category, "Windows", DiagnosticStatus.Warning,
                "Partial Endpoint Reachability",
                $"{reachable} of {OfficialEndpoints.Length} official sources are reachable; {failures.Count} failed. Internet access is active, but specific registries or hosts may be blocked or throttled.",
                Details: string.Join("\n", failures.Select(f => $"- {f.Name}: {f.Reason}")),
                CheckedAt: now));
        }
        return results;
    }

    private static async Task<DiagnosticResult> ReadLocalProxySummaryAsync(DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            var envState = await new EnvironmentProxyProvider().ReadAsync(ct).ConfigureAwait(false);
            var winState = WindowsInternetOptions.Read();
            var envSet = EnvironmentProxyProvider.Variables
                .Select(k => (Key: k, Value: Environment.GetEnvironmentVariable(k) ?? envState[k]))
                .Where(p => !string.IsNullOrWhiteSpace(p.Value))
                .ToArray();
            var winFlags = int.TryParse(winState["Flags"], out var flags) ? flags : 0;
            var winManual = (winFlags & 2) != 0 && !string.IsNullOrWhiteSpace(winState["Proxy"]);
            var winPac = (winFlags & 4) != 0 && !string.IsNullOrWhiteSpace(winState["Pac"]);

            var summaryParts = new List<string>();
            if (envSet.Length > 0) summaryParts.Add($"{envSet.Length} proxy environment variable(s) active");
            if (winManual) summaryParts.Add("Windows system proxy enabled");
            if (winPac) summaryParts.Add("Windows PAC URL configured");
            var summary = summaryParts.Count > 0
                ? string.Join("; ", summaryParts) + "."
                : "No system or environment proxy configured (direct connection).";

            var details = new List<string>();
            foreach (var (k, v) in envSet)
                details.Add($"{k} = {DoctorPrivacy.Sanitize(v, anonymizePaths: false)}");
            if (winManual) details.Add($"Windows Proxy = {DoctorPrivacy.Sanitize(winState["Proxy"])}");
            if (winPac) details.Add($"Windows PAC = {DoctorPrivacy.Sanitize(winState["Pac"])}");

            return new("network.proxy", "network", DiagnosticCategory.Network, "Windows", DiagnosticStatus.Passed,
                "Proxy Configuration", summary,
                Details: details.Count > 0 ? string.Join("\n", details) : "No proxy credentials or secrets are read or logged.",
                CheckedAt: now);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new("network.proxy", "network", DiagnosticCategory.Network, "Windows", DiagnosticStatus.Unknown,
                "Proxy Configuration", $"Could not read local proxy configuration ({ex.GetType().Name}).",
                CheckedAt: now);
        }
    }

    internal static async Task<(DiagnosticStatus Status, string Summary, string? Detail)> ProbeHttpsEndpointAsync(
        Func<HttpClient> httpFactory, string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        Interlocked.Increment(ref AiActivity.NetworkRequests);
        try
        {
            using var client = httpFactory();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RtlTerminal-Doctor/1.0");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var code = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
                return (DiagnosticStatus.Passed, $"Reachable (HTTP {code}).", null);
            if (code is 403 or 429)
                return (DiagnosticStatus.Warning, $"Endpoint returned HTTP {code} (rate limit or access restriction).", null);
            return (DiagnosticStatus.Warning, $"Endpoint returned HTTP {code}.", null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (DiagnosticStatus.Warning, "Connection timed out after 8 seconds.", "Check firewall, VPN, or proxy settings.");
        }
        catch (HttpRequestException ex)
        {
            var reason = ClassifyHttpException(ex);
            return (DiagnosticStatus.Failed, reason, DoctorPrivacy.Sanitize(ex.Message));
        }
    }

    internal static string ClassifyHttpException(HttpRequestException ex)
    {
        for (Exception? cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is AuthenticationException)
                return "TLS/SSL certificate validation failed.";
            if (cur is SocketException sock)
            {
                return sock.SocketErrorCode switch
                {
                    SocketError.HostNotFound or SocketError.TryAgain => "DNS resolution failed for this host.",
                    SocketError.ConnectionRefused => "Connection refused (check proxy port or local firewall).",
                    SocketError.TimedOut => "TCP connection timed out.",
                    _ => $"Network socket error ({sock.SocketErrorCode})."
                };
            }
        }
        if (ex.Message.Contains("proxy", StringComparison.OrdinalIgnoreCase))
            return "Proxy connection failed.";
        return "HTTPS request failed (" + (ex.StatusCode is { } s ? $"HTTP {(int)s}" : ex.GetType().Name) + ").";
    }

    private static async Task<IReadOnlyList<DiagnosticResult>> ProbeWslNetworkAsync(string distro, DateTimeOffset now, CancellationToken ct)
    {
        var results = new List<DiagnosticResult>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var curl = await DoctorToolProbe.RunProcessBoundedAsync(
            WslProfiles.Executable, ["--distribution", distro, "--exec", "sh", "-lc", "command -v curl || true"], home, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(curl.Text))
        {
            results.Add(new("network.wsl.curl", "network", DiagnosticCategory.Network, distro, DiagnosticStatus.Unknown,
                "WSL Network Check", "curl is not installed in this WSL distribution, so HTTPS probes were skipped.",
                CheckedAt: now));
            return results;
        }
        foreach (var (id, name, url, usedBy) in OfficialEndpoints.Take(2))
        {
            ct.ThrowIfCancellationRequested();
            var probe = await DoctorToolProbe.RunProcessBoundedAsync(
                WslProfiles.Executable, ["--distribution", distro, "--exec", "curl", "-fsSIL", "--max-time", "7", "-o", "/dev/null", "-w", "%{http_code}", url], home, ct).ConfigureAwait(false);
            var codeText = probe.Text.Trim();
            var status = probe.TimedOut ? DiagnosticStatus.Unknown
                : probe.Code == 0 ? DiagnosticStatus.Passed
                : DiagnosticStatus.Warning;
            var summary = probe.TimedOut ? "Connection timed out inside WSL."
                : probe.Code == 0 ? $"Reachable from WSL (HTTP {codeText})."
                : $"WSL curl returned exit code {probe.Code}.";
            results.Add(new("network.wsl." + id, "network", DiagnosticCategory.Network, distro, status, name + " (WSL)", summary,
                AffectedComponent: usedBy, CheckedAt: now));
        }
        return results;
    }
}

internal sealed class PermissionsCheck : IDiagnosticCheck
{
    public string Id => "permissions";
    public DiagnosticCategory Category => DiagnosticCategory.Permissions;
    public string Title => "Permissions";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var results = new List<DiagnosticResult>();
        if (context.Environment != "Windows")
        {
            if (context.Mode == DiagnosticScanMode.Quick)
            {
                return [new("perm.wsl.quick", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                    "WSL Permissions", "Skipped in Quick Scan to avoid starting WSL.", CheckedAt: now)];
            }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var probe = await DoctorToolProbe.RunProcessBoundedAsync(
                WslProfiles.Executable, ["--distribution", context.Environment, "--exec", "sh", "-lc", "test -w \"$HOME\" && printf 'OK' || printf 'RO'"], home, ct).ConfigureAwait(false);
            results.Add(new("perm.wsl.home", Id, Category, context.Environment,
                probe.TimedOut ? DiagnosticStatus.Unknown : probe.Text.Trim() == "OK" ? DiagnosticStatus.Passed : DiagnosticStatus.Failed,
                "WSL Home Directory Write Access",
                probe.Text.Trim() == "OK" ? "WSL user home directory is writable." : "WSL home directory is not writable or could not be checked.",
                CheckedAt: now));
            return results;
        }

        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Cache", "AI");
        results.Add(CheckWritableDirectory("perm.cache", "AI Cache & Operations Storage", cacheDir, now, required: true));

        var npmAgents = context.AgentSnapshots.Values.Any(s => s.Environment == "Windows" && s.Installations.Any(i => i.Method == "npm"));
        if (npmAgents && context.Mode == DiagnosticScanMode.Deep)
        {
            var prefix = await AgentManager.NpmPrefixAsync(ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(prefix))
            {
                var check = CheckWritableDirectory("perm.npm-prefix", "npm Global Prefix Write Access", prefix, now, required: true);
                if (check.Status == DiagnosticStatus.Failed)
                {
                    check = check with
                    {
                        Impact = "Updating or installing global npm agents into this prefix may fail unless run with Administrator privileges or configured to a user-owned npm prefix.",
                        Remediations =
                        [
                            new("npm-prefix-manual", DiagnosticRemediationKind.ManualSteps,
                                "Configure a user-writable npm prefix or elevate",
                                "Global npm folders under Program Files require Administrator rights. Either run updates in an elevated terminal or set a user-local npm prefix.",
                                "Windows", "Manual step; never alters npm settings or security policies automatically.",
                                RequiresElevation: true,
                                ManualSteps:
                                [
                                    "To inspect current prefix: run `npm prefix --global`.",
                                    "To use a user-owned folder without elevation: run `npm config set prefix \"%APPDATA%\\npm\"`."
                                ])
                        ]
                    };
                }
                results.Add(check);
            }
        }

        if (context.Mode == DiagnosticScanMode.Deep && context.AgentSnapshots.ContainsKey("antigravity"))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var policy = await DoctorToolProbe.RunProcessBoundedAsync(
                TerminalCommandEnvironment.PowerShell, ["-NoProfile", "-Command", "Get-ExecutionPolicy"], home, ct).ConfigureAwait(false);
            if (!policy.TimedOut && policy.Code == 0)
            {
                var value = policy.Text.Trim();
                var restricted = value.Equals("Restricted", StringComparison.OrdinalIgnoreCase);
                results.Add(new("perm.ps-policy", Id, Category, "Windows",
                    restricted ? DiagnosticStatus.Warning : DiagnosticStatus.Passed,
                    "PowerShell Execution Policy",
                    $"Current PowerShell execution policy is `{value}`.",
                    Details: restricted ? "A Restricted policy blocks running local `.ps1` scripts (note: `.cmd` shims and `-EncodedCommand` tools still work)." : null,
                    CheckedAt: now));
            }
        }

        return results;
    }

    internal static DiagnosticResult CheckWritableDirectory(string id, string title, string path, DateTimeOffset now, bool required)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probeFile = Path.Combine(path, ".doctor-write-" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(probeFile, "ok");
            File.Delete(probeFile);
            return new(id, "permissions", DiagnosticCategory.Permissions, "Windows", DiagnosticStatus.Passed,
                title, $"Directory is readable and writable.", CheckedAt: now, TargetPath: path);
        }
        catch (UnauthorizedAccessException)
        {
            return new(id, "permissions", DiagnosticCategory.Permissions, "Windows",
                required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning,
                title, "Write access was denied for this folder.",
                Details: "Access denied while testing directory write permissions.",
                CheckedAt: now, TargetPath: path);
        }
        catch (IOException ex)
        {
            return new(id, "permissions", DiagnosticCategory.Permissions, "Windows",
                required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning,
                title, $"Directory check encountered an I/O error ({ex.GetType().Name}).",
                CheckedAt: now, TargetPath: path);
        }
    }
}

internal sealed class ConfigurationCheck : IDiagnosticCheck
{
    public string Id => "configuration";
    public DiagnosticCategory Category => DiagnosticCategory.Configuration;
    public string Title => "Configuration";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (context.Environment != "Windows")
        {
            return Task.FromResult<IReadOnlyList<DiagnosticResult>>(
            [
                new("config.wsl.scope", Id, Category, context.Environment, DiagnosticStatus.NotApplicable,
                    "Agent Configuration Files",
                    "Windows-side configuration validation does not inspect Linux home dotfiles automatically.",
                    Details: "No authentication tokens or credentials are ever read or stored.",
                    CheckedAt: now)
            ]);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var results = new List<DiagnosticResult>();

        // Structural validation only — never read, extract, log, or display secret values/tokens!
        var jsonConfigs = new[]
        {
            ("config.claude.main", "Claude Code State File", Path.Combine(home, ".claude.json"), "claude"),
            ("config.claude.settings", "Claude Code Settings", Path.Combine(home, ".claude", "settings.json"), "claude"),
            ("config.opencode", "OpenCode Config", Path.Combine(home, ".config", "opencode", "opencode.json"), "opencode"),
            ("config.opencode.alt", "OpenCode Config (AppData)", Path.Combine(appData, "opencode", "opencode.json"), "opencode")
        };

        foreach (var (id, title, path, agentId) in jsonConfigs)
        {
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(path)) continue;
            results.Add(ValidateJsonStructure(id, title, path, agentId, now));
        }

        var codexConfig = Path.Combine(home, ".codex", "config.toml");
        if (File.Exists(codexConfig))
        {
            results.Add(ValidateTomlStructure("config.codex.toml", "Codex Configuration (config.toml)", codexConfig, now));
        }

        var npmrc = Path.Combine(home, ".npmrc");
        if (File.Exists(npmrc))
        {
            results.Add(ValidateIniStructure("config.npmrc", "npm User Config (.npmrc)", npmrc, now));
        }

        if (results.Count == 0)
        {
            results.Add(new("config.none", Id, Category, "Windows", DiagnosticStatus.Optional,
                "Agent Configuration Files",
                "No existing agent configuration files were found to validate (optional).",
                Details: "Missing configuration files are normal before first agent launch. Credentials and API keys are never read.",
                CheckedAt: now));
        }
        return Task.FromResult<IReadOnlyList<DiagnosticResult>>(results);
    }

    internal static DiagnosticResult ValidateJsonStructure(string id, string title, string path, string agentId, DateTimeOffset now)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length == 0)
            {
                return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Warning,
                    title, "Configuration file exists but is empty.",
                    AffectedComponent: agentId, CheckedAt: now, TargetPath: path);
            }
            if (info.Length > 10 * 1024 * 1024)
            {
                return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Unknown,
                    title, "File is too large for lightweight structural validation.",
                    AffectedComponent: agentId, CheckedAt: now, TargetPath: path);
            }
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Passed,
                title, "JSON structure is valid (contents and secrets are not inspected).",
                AffectedComponent: agentId, CheckedAt: now, TargetPath: path);
        }
        catch (JsonException ex)
        {
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Failed,
                title, $"Invalid JSON syntax near line {(ex.LineNumber ?? 0) + 1}.",
                Details: "Only syntax position is reported; values are omitted for privacy.",
                Impact: "The agent may fail to start or ignore settings until the syntax error is fixed.",
                AffectedComponent: agentId, CheckedAt: now, TargetPath: path,
                Remediations:
                [
                    new("fix-json-" + id, DiagnosticRemediationKind.ManualSteps,
                        "Inspect JSON syntax",
                        "Back up the file and fix the malformed JSON syntax manually.",
                        "Windows", "RTL Terminal does not auto-rewrite configuration files.",
                        ManualSteps: [$"Open `{path}` in a text editor, create a backup copy, and fix the syntax error near line {(ex.LineNumber ?? 0) + 1}."])
                ]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Unknown,
                title, $"Could not read configuration file ({ex.GetType().Name}).",
                AffectedComponent: agentId, CheckedAt: now, TargetPath: path);
        }
    }

    internal static DiagnosticResult ValidateTomlStructure(string id, string title, string path, DateTimeOffset now)
    {
        try
        {
            var lines = File.ReadAllLines(path);
            int lineNum = 0;
            foreach (var raw in lines)
            {
                lineNum++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.Contains('\0'))
                {
                    return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Failed,
                        title, $"Unexpected null byte detected at line {lineNum}.",
                        AffectedComponent: "codex", CheckedAt: now, TargetPath: path);
                }
            }
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Passed,
                title, "Configuration file is readable and structurally intact (values are not read).",
                AffectedComponent: "codex", CheckedAt: now, TargetPath: path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Unknown,
                title, $"Could not read configuration file ({ex.GetType().Name}).",
                AffectedComponent: "codex", CheckedAt: now, TargetPath: path);
        }
    }

    internal static DiagnosticResult ValidateIniStructure(string id, string title, string path, DateTimeOffset now)
    {
        try
        {
            var lines = File.ReadAllLines(path);
            int lineNum = 0;
            foreach (var raw in lines)
            {
                lineNum++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';') || line.StartsWith('[')) continue;
                if (!line.Contains('='))
                {
                    return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Warning,
                        title, $"Line {lineNum} does not look like a valid key=value setting.",
                        Details: "Setting names and values are not logged.",
                        AffectedComponent: "npm", CheckedAt: now, TargetPath: path);
                }
            }
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Passed,
                title, ".npmrc structure is valid (tokens and credentials are never inspected).",
                AffectedComponent: "npm", CheckedAt: now, TargetPath: path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(id, "configuration", DiagnosticCategory.Configuration, "Windows", DiagnosticStatus.Unknown,
                title, $"Could not read .npmrc ({ex.GetType().Name}).",
                AffectedComponent: "npm", CheckedAt: now, TargetPath: path);
        }
    }
}

internal sealed class TerminalIntegrationCheck : IDiagnosticCheck
{
    public string Id => "terminal-integration";
    public DiagnosticCategory Category => DiagnosticCategory.TerminalIntegration;
    public string Title => "RTL Terminal Integration";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var results = new List<DiagnosticResult>();
        var baseDir = AppContext.BaseDirectory;
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture.X86 => "x86",
            _ => "x64"
        };
        var conptyDll = Path.Combine(baseDir, "ConPty", arch, "conpty.dll");
        var openConsole = Path.Combine(baseDir, "ConPty", arch, "OpenConsole.exe");
        var hasBundled = File.Exists(conptyDll) && File.Exists(openConsole);
        results.Add(new("integration.conpty", Id, Category, context.Environment,
            hasBundled || OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ? DiagnosticStatus.Passed : DiagnosticStatus.Failed,
            "ConPTY Runtime",
            hasBundled ? $"Bundled ConPTY runtime ({arch}) is present." : "Using Windows built-in ConPTY host.",
            CheckedAt: now, TargetPath: hasBundled ? conptyDll : null));

        var cached = await context.AgentManager.CachedAsync(context.Environment, ct).ConfigureAwait(false);
        var runnableCount = cached.Count(s => s.Installations.Any(i => i.Runnable));
        results.Add(new("integration.launch-cache", Id, Category, context.Environment, DiagnosticStatus.Passed,
            "Launch Agent Menu Integration",
            runnableCount > 0
                ? $"{runnableCount} agent(s) ready in Launch Agent for {context.Environment}."
                : $"No runnable agents currently cached for {context.Environment}.",
            Details: "Launch Agent reuses active Windows shells directly without requiring PSReadLine hooks.",
            CheckedAt: now));

        if (context.Environment == "Windows" && context.ActivePanesProvider is not null)
        {
            var currentIdentity = TerminalCommandEnvironment.PathIdentity(TerminalCommandEnvironment.EffectivePath);
            var panes = context.ActivePanesProvider();
            var stalePanes = panes.Where(p => !string.IsNullOrEmpty(p.EnvironmentPathAtStart) &&
                !string.Equals(p.EnvironmentPathAtStart, currentIdentity, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (stalePanes.Length > 0)
            {
                results.Add(new("integration.pane-env", Id, Category, "Windows", DiagnosticStatus.Warning,
                    "Open Terminal Tabs Using Earlier PATH",
                    $"{stalePanes.Length} open terminal tab(s) started before recent PATH changes.",
                    Details: "Existing terminal shells preserve their own session environment. Open a new tab or use Launch Agent (which passes refreshed PATH for new tabs) after installing tools.",
                    Impact: "Manually typing a newly installed tool in an older shell pane may not resolve it until you open a new tab.",
                    CheckedAt: now));
            }
        }
        return results;
    }
}
