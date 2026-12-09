using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RtlTerminal.AI;

internal sealed class SystemEnvironmentCheck : IDiagnosticCheck
{
    public string Id => "system-environment";
    public DiagnosticCategory Category => DiagnosticCategory.SystemEnvironment;
    public string Title => "System Environment";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (context.Environment == "Windows")
        {
            var conptyOs = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);
            var wslModern = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);
            var elevated = ProcessPrivileges.IsElevated();
            var arch = RuntimeInformation.OSArchitecture.ToString();
            var status = conptyOs ? DiagnosticStatus.Passed : DiagnosticStatus.Failed;
            var summary = conptyOs
                ? $"Windows {Environment.OSVersion.Version} ({arch}) supports ConPTY{(wslModern ? " and modern WSL profiles" : "")}."
                : $"Windows {Environment.OSVersion.Version} ({arch}) is older than Windows 10 1809 required for ConPTY.";
            return
            [
                new(
                    Id: "system.windows",
                    CheckId: Id,
                    Category: Category,
                    Environment: context.Environment,
                    Status: status,
                    Title: "Windows OS & Architecture",
                    Summary: summary,
                    Details: $"OS: {RuntimeInformation.OSDescription}\nProcess Architecture: {RuntimeInformation.ProcessArchitecture}\nElevated: {(elevated ? "Yes (Administrator)" : "No (Standard user)")}",
                    Impact: conptyOs ? null : "Embedded AI terminal sessions require Windows 10 build 17763 or newer.",
                    AffectedComponent: "RTL Terminal / ConPTY",
                    CheckedAt: now)
            ];
        }

        if (!WslProfiles.IsAvailable)
        {
            return
            [
                new("system.wsl.unavailable", Id, Category, context.Environment, DiagnosticStatus.Failed,
                    "WSL Host Support", "wsl.exe was not found on Windows.",
                    Impact: "Cannot inspect or launch AI agents inside this WSL distribution.",
                    AffectedComponent: context.Environment, CheckedAt: now)
            ];
        }

        var distros = WslProfiles.Discover();
        var registered = distros.Contains(context.Environment, StringComparer.OrdinalIgnoreCase);
        if (!registered)
        {
            return
            [
                new("system.wsl.unregistered", Id, Category, context.Environment, DiagnosticStatus.Failed,
                    "WSL Distribution Registration", $"Distribution '{context.Environment}' is not currently registered.",
                    Impact: "Agents configured for this distribution cannot be launched.",
                    AffectedComponent: context.Environment, CheckedAt: now)
            ];
        }

        if (context.Mode == DiagnosticScanMode.Quick)
        {
            return
            [
                new("system.wsl.registered", Id, Category, context.Environment, DiagnosticStatus.Passed,
                    "WSL Distribution Registration", $"'{context.Environment}' is registered in Windows.",
                    Details: "Deep Scan will verify live kernel and shell responsiveness inside the distribution.",
                    AffectedComponent: context.Environment, CheckedAt: now)
            ];
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var uname = await DoctorToolProbe.RunProcessBoundedAsync(
            WslProfiles.Executable, ["--distribution", context.Environment, "--exec", "uname", "-srm"], home, ct).ConfigureAwait(false);
        if (uname.TimedOut)
        {
            return
            [
                new("system.wsl.uname", Id, Category, context.Environment, DiagnosticStatus.Unknown,
                    "WSL Linux Environment", $"Timed out probing '{context.Environment}'.",
                    Impact: "The distribution may still be starting or busy.",
                    AffectedComponent: context.Environment, CheckedAt: now)
            ];
        }
        if (uname.Code != 0)
        {
            return
            [
                new("system.wsl.uname", Id, Category, context.Environment, DiagnosticStatus.Failed,
                    "WSL Linux Environment", $"Distribution '{context.Environment}' failed to execute uname (exit {uname.Code}).",
                    Details: DoctorPrivacy.Sanitize(uname.Text.Trim()),
                    Impact: "Linux AI agents cannot start until the distribution boots cleanly.",
                    AffectedComponent: context.Environment, CheckedAt: now)
            ];
        }
        return
        [
            new("system.wsl.uname", Id, Category, context.Environment, DiagnosticStatus.Passed,
                "WSL Linux Environment", $"'{context.Environment}' is responsive ({uname.Text.Trim()}).",
                AffectedComponent: context.Environment, CheckedAt: now)
        ];
    }
}

internal sealed class ShellEnvironmentCheck : IDiagnosticCheck
{
    public string Id => "shell-environment";
    public DiagnosticCategory Category => DiagnosticCategory.ShellEnvironment;
    public string Title => "Shell Environment";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var results = new List<DiagnosticResult>();

        if (context.Environment == "Windows")
        {
            foreach (var (id, importance, reason) in new[]
            {
                ("cmd", DependencyImportance.Required, "Windows Command Prompt used as a primary terminal shell."),
                ("powershell", DependencyImportance.Required, "Windows PowerShell used for terminal sessions and verified AI management commands."),
                ("pwsh", DependencyImportance.Optional, "Optional modern PowerShell 7 profile."),
                ("gitbash", DependencyImportance.Optional, "Optional Git Bash shell profile and POSIX tooling on Windows.")
            })
            {
                ct.ThrowIfCancellationRequested();
                var probe = await context.ToolProbe.ProbeAsync(id, "Windows", deep, null, ct).ConfigureAwait(false);
                var status = probe.AccessDenied
                    ? (importance == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning)
                    : probe.TimedOut ? DiagnosticStatus.Unknown
                    : probe.Found && probe.Runnable ? DiagnosticStatus.Passed
                    : probe.Found ? DiagnosticStatus.Warning
                    : importance == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Optional;
                var summary = probe.AccessDenied
                    ? $"{probe.DisplayName} could not be accessed due to a permission error ({probe.Error ?? "Access denied"})."
                    : probe.TimedOut ? $"{probe.DisplayName} probe timed out."
                    : probe.Found && probe.Runnable ? $"{probe.DisplayName} is available{(probe.Version is not null ? " (" + probe.Version + ")" : "")}."
                    : probe.Found ? $"{probe.DisplayName} was found but failed verification ({probe.Error ?? "error"})."
                    : importance == DependencyImportance.Required ? $"{probe.DisplayName} was not found." : $"{probe.DisplayName} is not installed (optional).";
                var extraDetail = probe.AccessDeniedPaths is { Length: > 0 } denied ? "\nAccess denied paths:\n" + string.Join("\n", denied) : "";
                var repairs = new List<DiagnosticRemediation>();
                if (status != DiagnosticStatus.Passed && id is "pwsh" or "gitbash")
                {
                    var package = id == "pwsh" ? "Microsoft.PowerShell" : "Git.Git";
                    var docs = id == "pwsh" ? "https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows" : "https://git-scm.com/downloads/win";
                    if (!probe.Found && !probe.AccessDenied && !probe.TimedOut)
                    {
                        var winget = await context.ToolProbe.ProbeAsync("winget", "Windows", false, null, ct).ConfigureAwait(false);
                        if (winget.Runnable && winget.Path is { } exe)
                            repairs.Add(new("install-shell-" + id, DiagnosticRemediationKind.Command, "Install", "Install " + probe.DisplayName + " via WinGet (" + package + ").",
                                "Windows", "Downloads and installs the shell. Its installer may request administrator permission.", DocsUrl: docs,
                                InvalidateCheckIds: [Id, "path-environment"],
                                BuildPlan: (wd, _, _) => Task.FromResult(new CommandPlan(Guid.NewGuid(), exe,
                                    ["install", "--id", package, "--exact", "--source", "winget"], wd, "Windows", "Installing: " + probe.DisplayName, "WinGet"))));
                    }
                    repairs.Add(new("shell-docs-" + id, DiagnosticRemediationKind.Documentation, "Installation guide", "Official shell installation and troubleshooting instructions.",
                        "Windows", "Opens official documentation.", DocsUrl: docs));
                }
                else if (status is DiagnosticStatus.Failed or DiagnosticStatus.Warning && id is "cmd" or "powershell" && !probe.AccessDenied && !probe.TimedOut)
                {
                    var sfc = Path.Combine(Environment.SystemDirectory, "sfc.exe");
                    repairs.Add(new("repair-system-shell-" + id, DiagnosticRemediationKind.Command, "Fix", "Scan and repair protected Windows system files using SFC.",
                        "Windows", "Requires administrator permission. Can take several minutes; may require further DISM repair or a restart. No user files are deleted.",
                        DocsUrl: "https://support.microsoft.com/windows/using-system-file-checker-in-windows-365e0031-36b1-6031-f804-8fd86e0ef4ca", RequiresElevation: true,
                        InvalidateCheckIds: [Id], BuildPlan: (wd, _, _) => Task.FromResult(new CommandPlan(Guid.NewGuid(), sfc, ["/scannow"], wd, "Windows", "Repairing Windows shell files", "Windows SFC"))));
                }
                results.Add(new("shell." + id, Id, Category, "Windows", status, probe.DisplayName, summary,
                    Details: reason + extraDetail, Importance: importance, CheckedAt: now, TargetPath: probe.Path, Version: probe.Version, Remediations: repairs.ToArray()));
            }
            return results;
        }

        if (!deep)
        {
            results.Add(new("shell.wsl.quick", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                "WSL POSIX Shell", "Skipped shell execution in Quick Scan to avoid starting a stopped distribution.",
                Details: "Run Deep Scan to verify sh/bash availability inside " + context.Environment + ".",
                AffectedComponent: context.Environment, CheckedAt: now));
            return results;
        }

        var sh = await context.ToolProbe.ProbeAsync("sh", context.Environment, true, null, ct).ConfigureAwait(false);
        var bash = await context.ToolProbe.ProbeAsync("bash", context.Environment, true, null, ct).ConfigureAwait(false);
        results.Add(new("shell.wsl.sh", Id, Category, context.Environment,
            sh.TimedOut ? DiagnosticStatus.Unknown : sh.Found ? DiagnosticStatus.Passed : DiagnosticStatus.Failed,
            "POSIX Shell (sh)",
            sh.Found ? $"sh is available at {sh.Path}." : "POSIX /bin/sh was not found in this WSL distribution.",
            Importance: DependencyImportance.Required, CheckedAt: now, TargetPath: sh.Path));
        results.Add(new("shell.wsl.bash", Id, Category, context.Environment,
            bash.TimedOut ? DiagnosticStatus.Unknown : bash.Found && bash.Runnable ? DiagnosticStatus.Passed : DiagnosticStatus.Optional,
            "Bash Shell",
            bash.Found ? $"bash is available{(bash.Version is not null ? " (" + bash.Version + ")" : "")}." : "bash was not found (optional).",
            Importance: DependencyImportance.Optional, CheckedAt: now, TargetPath: bash.Path, Version: bash.Version));
        return results;
    }
}

internal sealed class WslEnvironmentCheck : IDiagnosticCheck
{
    public string Id => "wsl";
    public DiagnosticCategory Category => DiagnosticCategory.Wsl;
    public string Title => "WSL";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (!WslProfiles.IsAvailable)
        {
            return
            [
                new("wsl.availability", Id, Category, context.Environment,
                    context.Environment == "Windows" ? DiagnosticStatus.NotApplicable : DiagnosticStatus.Failed,
                    "Windows Subsystem for Linux",
                    context.Environment == "Windows"
                        ? "WSL is not installed. Not required unless you run AI agents inside Linux distributions."
                        : "wsl.exe is missing, so this WSL environment cannot run.",
                    Importance: context.Environment == "Windows" ? DependencyImportance.Optional : DependencyImportance.Required,
                    CheckedAt: now)
            ];
        }

        var distros = WslProfiles.Discover();
        var def = WslProfiles.DefaultDistribution();
        if (context.Environment == "Windows")
        {
            var status = distros.Count > 0 ? DiagnosticStatus.Passed : DiagnosticStatus.Optional;
            var summary = distros.Count > 0
                ? $"{distros.Count} WSL distribution(s) registered: {string.Join(", ", distros)}{(def is not null ? $" (default: {def})" : "")}."
                : "WSL is installed, with no Linux distributions registered (optional for Windows-only workflows).";
            return
            [
                new("wsl.distros", Id, Category, "Windows", status, "WSL Distributions", summary,
                    Details: "Enumerated from Windows registry without starting stopped distributions.",
                    Importance: DependencyImportance.Optional, CheckedAt: now, TargetPath: WslProfiles.Executable)
            ];
        }

        if (!distros.Contains(context.Environment, StringComparer.OrdinalIgnoreCase))
        {
            return
            [
                new("wsl.distro.missing", Id, Category, context.Environment, DiagnosticStatus.Failed,
                    "Selected WSL Distribution", $"Distribution '{context.Environment}' is not registered.",
                    CheckedAt: now)
            ];
        }

        if (context.Mode == DiagnosticScanMode.Quick)
        {
            return
            [
                new("wsl.distro.quick", Id, Category, context.Environment, DiagnosticStatus.Passed,
                    "Selected WSL Distribution", $"'{context.Environment}' is registered. Quick Scan did not boot the distribution.",
                    Details: "Run Deep Scan to verify active WSL execution and interop.",
                    CheckedAt: now)
            ];
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var ping = await DoctorToolProbe.RunProcessBoundedAsync(
            WslProfiles.Executable, ["--distribution", context.Environment, "--exec", "true"], home, ct).ConfigureAwait(false);
        return
        [
            new("wsl.distro.live", Id, Category, context.Environment,
                ping.TimedOut ? DiagnosticStatus.Unknown : ping.Code == 0 ? DiagnosticStatus.Passed : DiagnosticStatus.Failed,
                "WSL Distribution Execution",
                ping.TimedOut ? $"Timed out waiting for '{context.Environment}' to respond."
                    : ping.Code == 0 ? $"'{context.Environment}' started and executed commands cleanly."
                    : $"'{context.Environment}' returned exit code {ping.Code}.",
                Details: string.IsNullOrWhiteSpace(ping.Text) ? null : DoctorPrivacy.Sanitize(ping.Text.Trim()),
                CheckedAt: now, TargetPath: WslProfiles.Executable)
        ];
    }
}

internal sealed class DevelopmentRuntimesCheck : IDiagnosticCheck
{
    public string Id => "development-runtimes";
    public DiagnosticCategory Category => DiagnosticCategory.DevelopmentRuntimes;
    public string Title => "Development Runtimes";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var results = new List<DiagnosticResult>();

        var npmAgents = context.AgentSnapshots.Values
            .Where(s => s.Environment == context.Environment && s.Installations.Any(i => i.Method == "npm"))
            .Select(s => AgentCatalog.All.FirstOrDefault(d => d.Id == s.Id)?.Name ?? s.Id)
            .ToArray();
        var nodeImportance = npmAgents.Length > 0 ? DependencyImportance.Required : DependencyImportance.Optional;
        var nodeReason = npmAgents.Length > 0
            ? $"Required by npm-installed agent(s): {string.Join(", ", npmAgents)}."
            : "Optional unless installing or running npm-based AI agents (Codex CLI, MiMo Code, or npm Claude Code).";

        if (context.Environment != "Windows" && !deep)
        {
            foreach (var (id, imp, reason) in new[]
            {
                ("node", nodeImportance, nodeReason),
                ("bun", DependencyImportance.Optional, "Optional standalone JavaScript runtime. A bun.exe process started by an agent may be its bundled runtime, not an installed Bun CLI."),
                ("python", DependencyImportance.Optional, "Optional Python runtime for auxiliary tools and scripts.")
            })
            {
                results.Add(new("runtime." + id, Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                    DoctorToolProbe.DisplayNameFor(id), "Not probed during Quick Scan to avoid starting WSL.",
                    Details: reason, Importance: imp, CheckedAt: now));
            }
            return results;
        }

        foreach (var (id, imp, reason, wingetPkg, docsUrl) in new[]
        {
            ("node", nodeImportance, nodeReason, "OpenJS.NodeJS.LTS", "https://nodejs.org/"),
            ("bun", DependencyImportance.Optional, "Optional standalone JavaScript runtime. A bun.exe process started by an agent may be its bundled runtime, not an installed Bun CLI.", (string?)null, "https://bun.sh/"),
            ("python", DependencyImportance.Optional, "Optional Python runtime (not required by built-in AI CLIs unless a specific workflow uses Python).", (string?)null, "https://www.python.org/")
        })
        {
            ct.ThrowIfCancellationRequested();
            var probe = await context.ToolProbe.ProbeAsync(id, context.Environment, deep, null, ct).ConfigureAwait(false);
            var status = probe.AccessDenied
                ? (imp == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning)
                : probe.TimedOut ? DiagnosticStatus.Unknown
                : probe.Found && probe.Runnable ? DiagnosticStatus.Passed
                : probe.Found ? DiagnosticStatus.Warning
                : imp == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Optional;
            var summary = probe.AccessDenied
                ? $"{probe.DisplayName} encountered an access error ({probe.Error ?? "Access denied"}). Administrator privileges or folder permissions may be required."
                : probe.TimedOut ? $"{probe.DisplayName} probe timed out."
                : probe.Found && probe.Runnable ? $"{probe.DisplayName} detected{(probe.Version is not null ? " (" + probe.Version + ")" : "")}."
                : probe.Found ? $"{probe.DisplayName} was found at {probe.Path} but failed verification ({probe.Error ?? "error"})."
                : imp == DependencyImportance.Required ? $"{probe.DisplayName} is missing, but is needed by {string.Join(", ", npmAgents)}."
                : $"{probe.DisplayName} is not installed (optional).";

            var rems = new List<DiagnosticRemediation>();
            if (!probe.Found && !probe.AccessDenied && id == "node" && context.Environment == "Windows")
            {
                var winget = await context.ToolProbe.ProbeAsync("winget", "Windows", false, null, ct).ConfigureAwait(false);
                if (winget.Found && winget.Path is { } wingetExe)
                {
                    rems.Add(new(
                        "install-node-winget", DiagnosticRemediationKind.Command,
                        "Install Node.js LTS via WinGet",
                        "Installs the official OpenJS.NodeJS.LTS package in a real terminal tab.",
                        "Windows",
                        "Adds Node.js and npm globally. New terminals or Environment Refresh are needed after install.",
                        DocsUrl: docsUrl,
                        InvalidateCheckIds: [Id, "package-managers", "dependencies", "path-environment"],
                        BuildPlan: (wd, _, _) => Task.FromResult(new CommandPlan(
                            Guid.NewGuid(), wingetExe,
                            ["install", "--id", wingetPkg!, "--exact", "--source", "winget"],
                            wd, "Windows", "Installing: Node.js LTS", "WinGet"))));
                }
                rems.Add(new("node-docs", DiagnosticRemediationKind.Documentation,
                    "Open official Node.js downloads", "Download the Windows LTS installer from nodejs.org.",
                    "Windows", "Read-only documentation link.", DocsUrl: docsUrl));
            }
            var extraDetails = (probe.AllPaths.Length > 1 ? "\nMultiple locations found: " + string.Join(", ", probe.AllPaths) : "") +
                (probe.AccessDeniedPaths is { Length: > 0 } denied ? "\nAccess denied paths:\n" + string.Join("\n", denied) : "");
            results.Add(new("runtime." + id, Id, Category, context.Environment, status, probe.DisplayName, summary,
                Details: reason + extraDetails,
                AffectedComponent: npmAgents.Length > 0 && id == "node" ? string.Join(", ", npmAgents) : null,
                Importance: imp, CheckedAt: now, TargetPath: probe.Path, Version: probe.Version,
                Remediations: rems.ToArray()));
        }
        return results;
    }
}

internal sealed class DevelopmentToolsCheck : IDiagnosticCheck
{
    public string Id => "development-tools";
    public DiagnosticCategory Category => DiagnosticCategory.DevelopmentTools;
    public string Title => "Development Tools";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var claudeInstalled = context.AgentSnapshots.TryGetValue("claude", out var claudeSnap) && claudeSnap.Installations.Any(i => i.Runnable);
        var importance = DependencyImportance.Recommended;
        var reason = claudeInstalled && context.Environment == "Windows"
            ? "Recommended by Claude Code on Windows and used by coding agents for repository operations."
            : "Recommended for git-based coding workflows; optional if no installed agent requires it.";

        if (context.Environment != "Windows" && !deep)
        {
            return
            [
                new("tools.git", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                    "Git", "Not probed during Quick Scan to avoid starting WSL.",
                    Details: reason, Importance: importance, CheckedAt: now)
            ];
        }

        var probe = await context.ToolProbe.ProbeAsync("git", context.Environment, deep, null, ct).ConfigureAwait(false);
        var status = probe.AccessDenied ? DiagnosticStatus.Warning
            : probe.TimedOut ? DiagnosticStatus.Unknown
            : probe.Found && probe.Runnable ? DiagnosticStatus.Passed
            : probe.Found ? DiagnosticStatus.Warning
            : importance == DependencyImportance.Recommended ? DiagnosticStatus.Warning : DiagnosticStatus.Optional;
        var summary = probe.AccessDenied ? $"Git encountered an access error ({probe.Error ?? "Access denied"})."
            : probe.TimedOut ? "Git probe timed out."
            : probe.Found && probe.Runnable ? $"Git is available{(probe.Version is not null ? " (" + probe.Version + ")" : "")}."
            : probe.Found ? $"Git was found at {probe.Path} but failed verification."
            : importance == DependencyImportance.Recommended ? "Git was not found (recommended for coding workflows)."
            : "Git is not installed (recommended for coding workflows).";

        var rems = new List<DiagnosticRemediation>();
        if (!probe.Found && !probe.AccessDenied && context.Environment == "Windows")
        {
            var winget = await context.ToolProbe.ProbeAsync("winget", "Windows", false, null, ct).ConfigureAwait(false);
            var installerPath = winget.Runnable ? winget.Path : null;
            rems.Add(new("install-git-winget", DiagnosticRemediationKind.Command, "Install Git",
                "Download and install Git for Windows with progress in a terminal tab.", "Windows",
                "Installs Git and Git Bash. Uses WinGet when available, otherwise the verified official Git for Windows installer.",
                DocsUrl: "https://git-scm.com/downloads/win",
                InvalidateCheckIds: [Id, "shell-environment", "dependencies", "path-environment"],
                BuildPlan: (wd, _, _) => Task.FromResult(DoctorGitInstaller.Plan(installerPath, wd))));
            rems.Add(new("git-docs", DiagnosticRemediationKind.Documentation,
                "Open Git downloads", "Download Git for Windows from git-scm.com.",
                "Windows", "Read-only documentation link.", DocsUrl: "https://git-scm.com/downloads/win"));
        }

        var deniedDetails = probe.AccessDeniedPaths is { Length: > 0 } denied ? "\nAccess denied paths:\n" + string.Join("\n", denied) : "";
        return
        [
            new("tools.git", Id, Category, context.Environment, status, "Git", summary,
                Details: reason + deniedDetails, AffectedComponent: claudeInstalled ? "Claude Code" : null,
                Importance: importance, CheckedAt: now, TargetPath: probe.Path, Version: probe.Version,
                Remediations: rems.ToArray())
        ];
    }
}

internal sealed class PackageManagersCheck : IDiagnosticCheck
{
    public string Id => "package-managers";
    public DiagnosticCategory Category => DiagnosticCategory.PackageManagers;
    public string Title => "Package Managers";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var results = new List<DiagnosticResult>();

        var npmAgents = context.AgentSnapshots.Values
            .Where(s => s.Environment == context.Environment && s.Installations.Any(i => i.Method == "npm"))
            .Select(s => AgentCatalog.All.FirstOrDefault(d => d.Id == s.Id)?.Name ?? s.Id)
            .ToArray();
        var wingetAgents = context.AgentSnapshots.Values
            .Where(s => s.Environment == context.Environment && s.Installations.Any(i => i.Method == "WinGet"))
            .Select(s => AgentCatalog.All.FirstOrDefault(d => d.Id == s.Id)?.Name ?? s.Id)
            .ToArray();

        if (context.Environment != "Windows")
        {
            if (!deep)
            {
                results.Add(new("pkg.wsl.quick", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                    "Linux Package Managers & npm", "Not probed during Quick Scan to avoid starting WSL.",
                    CheckedAt: now));
                return results;
            }
            var npm = await context.ToolProbe.ProbeAsync("npm", context.Environment, true, null, ct).ConfigureAwait(false);
            var npmImp = DependencyImportance.Required;
            results.Add(new("pkg.npm", Id, Category, context.Environment,
                npm.TimedOut ? DiagnosticStatus.Unknown : npm.Found && npm.Runnable ? DiagnosticStatus.Passed : npmImp == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Optional,
                "npm (WSL)",
                npm.Found && npm.Runnable ? $"npm is available{(npm.Version is not null ? " (" + npm.Version + ")" : "")}." : npmImp == DependencyImportance.Required ? "npm is missing in WSL." : "npm is not installed in WSL (optional).",
                Importance: npmImp, CheckedAt: now, TargetPath: npm.Path, Version: npm.Version));
            return results;
        }

        foreach (var (id, imp, usedBy) in new[]
        {
            ("npm", DependencyImportance.Required, npmAgents),
            ("winget", wingetAgents.Length > 0 ? DependencyImportance.Required : DependencyImportance.Optional, wingetAgents),
            ("scoop", DependencyImportance.Optional, Array.Empty<string>()),
            ("choco", DependencyImportance.Optional, Array.Empty<string>())
        })
        {
            ct.ThrowIfCancellationRequested();
            var probe = await context.ToolProbe.ProbeAsync(id, "Windows", deep, null, ct).ConfigureAwait(false);
            var status = probe.AccessDenied
                ? (imp == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Warning)
                : probe.TimedOut ? DiagnosticStatus.Unknown
                : probe.Found && probe.Runnable ? DiagnosticStatus.Passed
                : probe.Found ? DiagnosticStatus.Warning
                : imp == DependencyImportance.Required ? DiagnosticStatus.Failed : DiagnosticStatus.Optional;
            var summary = probe.AccessDenied
                ? $"{probe.DisplayName} encountered an access error ({probe.Error ?? "Access denied"})."
                : probe.TimedOut ? $"{probe.DisplayName} probe timed out."
                : probe.Found && probe.Runnable ? $"{probe.DisplayName} is available{(probe.Version is not null ? " (" + probe.Version + ")" : "")}."
                : probe.Found ? $"{probe.DisplayName} was found at {probe.Path} but failed verification."
                : imp == DependencyImportance.Required ? $"{probe.DisplayName} is missing (required by {string.Join(", ", usedBy)})."
                : $"{probe.DisplayName} is not installed (optional).";

            var details = usedBy.Length > 0 ? $"Used by: {string.Join(", ", usedBy)}" : "Optional package manager on Windows.";
            if (probe.AccessDeniedPaths is { Length: > 0 } denied)
                details += "\nAccess denied paths:\n" + string.Join("\n", denied);
            if (id == "npm" && deep && probe.Found && probe.Runnable)
            {
                var prefix = await AgentManager.NpmPrefixAsync(ct).ConfigureAwait(false);
                if (prefix is not null) details += $"\nGlobal prefix: {prefix}";
            }
            var remediations = new List<DiagnosticRemediation>();
            if (id == "npm")
            {
                if (!probe.Found && !probe.AccessDenied && !probe.TimedOut)
                {
                    var winget = await context.ToolProbe.ProbeAsync("winget", "Windows", false, null, ct).ConfigureAwait(false);
                    var installerPath = winget.Runnable ? winget.Path : null;
                    remediations.Add(new("install-npm-node-lts", DiagnosticRemediationKind.Command, "Install npm",
                        "Install npm with Node.js LTS. Live output is shown in a terminal tab.", "Windows",
                        "Installs or reinstalls system Node.js LTS and npm. Review existing Node version managers before proceeding. Without WinGet, the official nodejs.org MSI is downloaded and its checksum and signature are verified.",
                        DocsUrl: "https://docs.npmjs.com/downloading-and-installing-node-js-and-npm/",
                        InvalidateCheckIds: [Id, "development-runtimes", "dependencies", "path-environment"],
                        BuildPlan: (wd, _, _) => Task.FromResult(DoctorNpmInstaller.Plan(installerPath, wd))));
                }
                remediations.Add(new("npm-official-installer", DiagnosticRemediationKind.Documentation, "Node.js and npm installer",
                    "npm is included with Node.js. Install the official Windows LTS installer if WinGet is unavailable.",
                    "Windows", "Opens official installation instructions.", DocsUrl: "https://docs.npmjs.com/downloading-and-installing-node-js-and-npm/"));
                if (status == DiagnosticStatus.Failed && !probe.AccessDenied)
                    summary = probe.Found ? "npm was found but is not usable. Agent package installation is blocked until it is repaired." : "npm is missing. Install npm to enable npm-based agent installation and updates.";
                details = "Required for npm-based AI agent installation and updates. Native agents may still run without npm. " + details;
            }
            results.Add(new("pkg." + id, Id, Category, "Windows", status, probe.DisplayName, summary,
                Details: details, AffectedComponent: usedBy.Length > 0 ? string.Join(", ", usedBy) : null,
                Importance: imp, CheckedAt: now, TargetPath: probe.Path, Version: probe.Version, Remediations: remediations.ToArray()));
        }
        return results;
    }
}

internal sealed class AiAgentsDiagnosticCheck : IDiagnosticCheck
{
    public string Id => "ai-agents";
    public DiagnosticCategory Category => DiagnosticCategory.AiAgents;
    public string Title => "AI Agents";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var results = new List<DiagnosticResult>();
        var deep = context.Mode == DiagnosticScanMode.Deep;
        var cached = await context.AgentManager.CachedAsync(context.Environment, ct).ConfigureAwait(false);
        var byId = cached.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var freshSnapshots = new Dictionary<string, AgentSnapshot>(StringComparer.Ordinal);

        foreach (var def in AgentCatalog.All)
        {
            ct.ThrowIfCancellationRequested();
            AgentSnapshot snap;
            if (deep)
            {
                var priorPath = byId.GetValueOrDefault(def.Id)?.Installations.FirstOrDefault()?.Path;
                snap = await context.AgentManager.DetectAsync(def.Id, context.Environment, context.Environment == "Windows" ? priorPath : null, ct).ConfigureAwait(false);
            }
            else if (byId.TryGetValue(def.Id, out var existing))
            {
                // Quick Scan: reuse shared cache and perform local Windows file existence check without starting WSL or spawning probes.
                if (context.Environment == "Windows")
                {
                    var accessErrors = new List<string>();
                    var verified = existing.Installations.Where(i =>
                    {
                        var access = DoctorToolProbe.ProbeFileAccess(i.Path);
                        if (access == DirectoryAccessState.AccessDenied)
                        {
                            accessErrors.Add("Access denied: " + i.Path);
                            return true;
                        }
                        return access == DirectoryAccessState.Exists;
                    }).ToArray();
                    snap = accessErrors.Count > 0
                        ? existing with
                        {
                            Installations = verified.Select(i => DoctorToolProbe.ProbeFileAccess(i.Path) == DirectoryAccessState.AccessDenied ? i with { Runnable = false } : i).ToArray(),
                            State = AgentState.Unknown,
                            Diagnostic = string.Join("\n", accessErrors)
                        }
                        : verified.Length == existing.Installations.Length
                            ? existing
                            : existing with
                            {
                                Installations = verified,
                                State = verified.Any(i => i.Runnable) ? AgentState.Installed : verified.Length > 0 ? AgentState.Unknown : AgentState.NotInstalled
                            };
                }
                else
                {
                    snap = existing;
                }
            }
            else if (context.Environment == "Windows")
            {
                // Local file presence check only (no process execution during Quick Scan if uncached).
                var candidates = AgentProcesses.Find(def.Command).Take(4).ToArray();
                snap = candidates.Length > 0
                    ? new(def.Id, "Windows", AgentState.Installed, candidates.Select(p => new AgentInstallation(p, null, "Unknown", true)).ToArray(), now)
                    : new(def.Id, "Windows", AgentState.NotInstalled, [], now);
            }
            else
            {
                snap = new(def.Id, context.Environment, AgentState.Unknown, [], DateTimeOffset.MinValue, "Not checked in Quick Scan (WSL).");
            }

            freshSnapshots[def.Id] = snap;
            var selected = snap.Installations.FirstOrDefault(i => i.Runnable) ?? snap.Installations.FirstOrDefault();
            var multiRunnable = snap.Installations.Count(i => i.Runnable) > 1;

            DiagnosticStatus status;
            string summary;
            if (context.Environment != "Windows" && !deep && snap.Checked == DateTimeOffset.MinValue)
            {
                status = DiagnosticStatus.NotChecked;
                summary = "Not checked in Quick Scan. Run Deep Scan to inspect inside " + context.Environment + ".";
            }
            else if (selected is { Runnable: true })
            {
                status = multiRunnable ? DiagnosticStatus.Warning : DiagnosticStatus.Passed;
                summary = multiRunnable
                    ? $"Installed via {selected.Method}{(selected.Version is not null ? " (" + selected.Version + ")" : "")}; {snap.Installations.Length} installations detected (potential PATH shadowing)."
                    : $"Installed and runnable via {selected.Method}{(selected.Version is not null ? " (" + selected.Version + ")" : "")}.";
            }
            else if (snap.State == AgentState.Unknown && snap.Diagnostic is not null &&
                (snap.Diagnostic.Contains("UnauthorizedAccess", StringComparison.OrdinalIgnoreCase) ||
                 snap.Diagnostic.Contains("Access denied", StringComparison.OrdinalIgnoreCase) ||
                 snap.Diagnostic.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)))
            {
                status = DiagnosticStatus.Warning;
                summary = "Access denied while inspecting executable (permissions or Administrator privileges may be required).";
            }
            else if (snap.State == AgentState.Unknown && snap.Installations.Length > 0)
            {
                status = DiagnosticStatus.Unknown;
                summary = "Executable found, but version/runnability probe did not succeed or timed out.";
            }
            else if (snap.State == AgentState.Unknown)
            {
                status = DiagnosticStatus.Unknown;
                summary = snap.Diagnostic ?? "Agent detection returned an inconclusive state.";
            }
            else
            {
                status = DiagnosticStatus.Optional;
                summary = $"Not installed in {context.Environment}.";
            }

            var rems = new List<DiagnosticRemediation>();
            if (selected is { Runnable: true } && AgentDoctor.Supports(def, selected))
            {
                var capturedSnap = snap;
                var capturedSelected = selected;
                rems.Add(new(
                    "agent-doctor-" + def.Id, DiagnosticRemediationKind.Command,
                    $"Run {def.Name} built-in doctor",
                    $"Executes `{def.Command} doctor` in a real terminal tab.",
                    context.Environment,
                    "Read-only or interactive agent diagnostics in a new terminal tab; does not modify existing sessions.",
                    DocsUrl: def.Docs,
                    BuildPlan: (_, _, _) => Task.FromResult(AgentDoctor.Plan(def, capturedSnap, capturedSelected))));
            }
            if (selected is { Runnable: true } && AgentUpdates.Supports(def, snap, selected, AgentAction.Update))
            {
                var capturedSnap = snap;
                var capturedSelected = selected;
                rems.Add(new(
                    "agent-update-" + def.Id, DiagnosticRemediationKind.Command,
                    $"Update {def.Name} ({capturedSnap.LatestVersion})",
                    $"Runs the verified {capturedSelected.Method} update command in a new terminal tab.",
                    context.Environment,
                    "Updates this agent installation.",
                    DocsUrl: def.Docs,
                    InvalidateCheckIds: [Id, "dependencies"],
                    BuildPlan: async (wd, _, token) =>
                    {
                        var prefix = capturedSelected.Method == "npm" ? await AgentManager.NpmPrefixAsync(token).ConfigureAwait(false) : null;
                        return AgentManager.Plan(def, capturedSnap, capturedSelected, AgentAction.Update, wd, prefix);
                    }));
            }
            if (snap.State == AgentState.NotInstalled && AgentUpdates.Supports(def, snap, null, AgentAction.Install))
            {
                var capturedSnap = snap;
                rems.Add(new(
                    "agent-install-" + def.Id, DiagnosticRemediationKind.Command,
                    $"Install {def.Name}",
                    $"Runs the verified {context.Environment} installation command after confirmation.",
                    context.Environment,
                    "Installs " + def.Name + " in a new terminal tab.",
                    DocsUrl: def.Docs,
                    InvalidateCheckIds: [Id, "dependencies", "path-environment"],
                    BuildPlan: (wd, _, _) => Task.FromResult(AgentManager.Plan(def, capturedSnap, null, AgentAction.Install, wd))));
            }
            if (!string.IsNullOrEmpty(def.Docs))
            {
                rems.Add(new("agent-docs-" + def.Id, DiagnosticRemediationKind.Documentation,
                    "Official documentation", $"View setup documentation for {def.Name}.",
                    context.Environment, "Opens external browser documentation.", DocsUrl: def.Docs));
            }

            var detailsLines = new List<string>();
            if (!string.IsNullOrWhiteSpace(snap.Diagnostic)) detailsLines.Add(DoctorPrivacy.Sanitize(snap.Diagnostic));
            if (snap.Installations.Length > 1)
                detailsLines.Add("Installations:\n" + string.Join("\n", snap.Installations.Select(i => $"- [{i.Method}] {i.Version ?? "?"} · {i.Path}")));
            detailsLines.Add("Prerequisites: " + def.Prerequisites);

            results.Add(new("agent." + def.Id, Id, Category, context.Environment, status, def.Name, summary,
                Details: string.Join("\n", detailsLines),
                AffectedComponent: def.Name,
                CheckedAt: snap.Checked == default ? now : snap.Checked,
                FromCache: !deep && byId.ContainsKey(def.Id),
                TargetPath: selected?.Path,
                Version: selected?.Version,
                Remediations: rems.ToArray()));
        }

        context.AgentSnapshots = freshSnapshots;
        return results;
    }
}

internal sealed class PathEnvironmentCheck : IDiagnosticCheck
{
    public string Id => "path-environment";
    public DiagnosticCategory Category => DiagnosticCategory.PathEnvironment;
    public string Title => "PATH & Environment";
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
                results.Add(new("path.wsl.quick", Id, Category, context.Environment, DiagnosticStatus.NotChecked,
                    "WSL PATH", "Not checked in Quick Scan to avoid starting WSL.", CheckedAt: now));
                return results;
            }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var envOut = await DoctorToolProbe.RunProcessBoundedAsync(
                WslProfiles.Executable, ["--distribution", context.Environment, "--exec", "sh", "-lc", "printf '%s' \"$PATH\""], home, ct).ConfigureAwait(false);
            results.Add(new("path.wsl", Id, Category, context.Environment,
                envOut.TimedOut ? DiagnosticStatus.Unknown : envOut.Code == 0 && !string.IsNullOrWhiteSpace(envOut.Text) ? DiagnosticStatus.Passed : DiagnosticStatus.Warning,
                "WSL PATH",
                envOut.Code == 0 ? $"WSL PATH contains {envOut.Text.Split(':', StringSplitOptions.RemoveEmptyEntries).Length} entries." : "Could not read WSL PATH.",
                CheckedAt: now));
            return results;
        }

        var analysis = context.ToolProbe.AnalyzeWindowsPath(context.AgentSnapshots);

        if (analysis.ProcessPathStale)
        {
            results.Add(new("path.stale", Id, Category, "Windows", DiagnosticStatus.Warning,
                "Process PATH Out of Sync",
                $"{analysis.MissingFromProcessPath.Length} directory entry(ies) from User/Machine PATH are not in RTL Terminal's current process PATH.",
                Details: "Missing from current process:\n" + string.Join("\n", analysis.MissingFromProcessPath.Take(10)),
                Impact: "Newly installed agents or runtimes may not be resolved until environment refresh or opening a fresh shell.",
                AffectedComponent: "RTL Terminal Environment",
                CheckedAt: now,
                Remediations:
                [
                    new("refresh-process-env", DiagnosticRemediationKind.EnvironmentRefresh,
                        "Refresh RTL Terminal Environment",
                        "Imports updated Machine/User PATH and proxy variables into RTL Terminal's process environment while keeping all open tabs and custom session variables intact.",
                        "Windows",
                        "Safe in-process refresh. Does not close or modify already running terminal panes.",
                        InvalidateCheckIds: [Id, "development-runtimes", "package-managers", "ai-agents", "terminal-integration"])
                ]));
        }
        else
        {
            results.Add(new("path.sync", Id, Category, "Windows", DiagnosticStatus.Passed,
                "Process PATH Synchronization",
                "RTL Terminal's process PATH includes all active Machine and User PATH directories.",
                CheckedAt: now));
        }

        if (analysis.ShadowedTools.Length > 0)
        {
            results.Add(new("path.shadowing", Id, Category, "Windows", DiagnosticStatus.Warning,
                "Multiple Tool / Agent Versions on PATH",
                $"Detected {analysis.ShadowedTools.Length} tool(s) present in multiple PATH directories: {string.Join(", ", analysis.ShadowedTools.Select(s => s.Tool))}.",
                Details: string.Join("\n", analysis.ShadowedTools.Select(s => $"{s.Tool}: {string.Join(" -> ", s.Paths)}")),
                Impact: "The first matching directory on PATH shadows later installations and can cause version mismatches.",
                CheckedAt: now,
                Remediations:
                [
                    new("shadowing-manual", DiagnosticRemediationKind.ManualSteps,
                        "Review PATH precedence",
                        "Check which installation you want prioritized in Windows Environment Variables.",
                        "Windows", "Manual review; RTL Terminal will not automatically delete or reorder PATH entries.",
                        ManualSteps:
                        [
                            "Open Windows Settings -> System -> About -> Advanced system settings -> Environment Variables.",
                            "Compare the listed directories and keep your preferred installation directory higher in PATH, or remove the unwanted duplicate."
                        ])
                ]));
        }

        if (analysis.AccessDeniedEntries.Length > 0)
        {
            results.Add(new("path.access-denied", Id, Category, "Windows", DiagnosticStatus.Warning,
                "Access Denied on PATH Directories",
                $"{analysis.AccessDeniedEntries.Length} PATH directory(ies) could not be accessed in standard user mode (Administrator privileges or updated permissions may be required).",
                Details: string.Join("\n", analysis.AccessDeniedEntries) +
                    "\n\nThese paths may work when running as Administrator, but cannot be scanned or resolved under the current user permissions.",
                Impact: "Tools inside access-restricted PATH directories cannot be discovered or executed without sufficient permissions.",
                AffectedComponent: "Windows PATH / Permissions",
                CheckedAt: now,
                Remediations:
                [
                    new("access-denied-manual", DiagnosticRemediationKind.ManualSteps,
                        "Check folder permissions or run elevated",
                        "Grant read/execute access to your user account on the listed folders, or run elevated if those tools intentionally require Administrator access.",
                        "Windows", "Manual step; RTL Terminal never modifies Windows folder ACLs or automatically elevates privileges.",
                        RequiresElevation: true,
                        ManualSteps:
                        [
                            "Verify whether the listed folders belong to tools installed only for Administrators.",
                            "Right-click the folder -> Properties -> Security to inspect permissions for your user account, or test in an elevated terminal."
                        ])
                ]));
        }

        if (analysis.UnverifiedEntries.Length > 0)
        {
            results.Add(new("path.unverified-dirs", Id, Category, "Windows", DiagnosticStatus.Unknown,
                "PATH Directories Not Verified",
                $"{analysis.UnverifiedEntries.Length} PATH directory(ies) could not be verified.",
                Details: string.Join("\n", analysis.UnverifiedEntries),
                Impact: "Unavailable drives, network paths or filesystem errors are not evidence of obsolete PATH entries. No cleanup is recommended from this result.",
                CheckedAt: now));
        }

        if (analysis.NonExistentEntries.Length > 0)
        {
            results.Add(new("path.missing-dirs", Id, Category, "Windows", DiagnosticStatus.Optional,
                "PATH Directories Not Found",
                $"{analysis.NonExistentEntries.Length} PATH directory(ies) were not found during this scan (non-blocking).",
                Details: string.Join("\n", analysis.NonExistentEntries),
                Impact: "Informational only. A missing PATH folder does not mean an agent is missing: it may be installed elsewhere. Remove an entry only after confirming it is obsolete.",
                Importance: DependencyImportance.Optional,
                CheckedAt: now,
                Remediations:
                [
                    new("cleanup-confirmed-path", DiagnosticRemediationKind.InternalRepair,
                        "Fix PATH", "Remove only the listed entries that are still confirmed missing from User, Machine and current-process PATH.",
                        "Windows", "An encrypted recovery snapshot is saved first. Recreated folders, inaccessible paths and unrelated PATH entries are preserved. Existing terminal processes are unaffected.",
                        RequiresElevation: true, InvalidateCheckIds: [Id, "development-runtimes", "package-managers", "ai-agents"],
                        Apply: token => Task.Run(() => { token.ThrowIfCancellationRequested(); return DoctorPathRepair.Clean(analysis.NonExistentEntries); }, token)),
                    new("missing-dirs-manual", DiagnosticRemediationKind.ManualSteps,
                        "Review stale PATH entries",
                        "Optionally remove obsolete directories in Windows Environment Variables if you no longer use those tools.",
                        "Windows", "Manual step; RTL Terminal never rewrites your Windows PATH automatically.",
                        ManualSteps:
                        [
                            "Inspect the listed paths to confirm none belong to a disconnected drive or a tool you still expect to run.",
                            "Remove obsolete entries via Windows Environment Variables if desired."
                        ])
                ]));
        }

        if (analysis.MissingAgentBinDirs.Length > 0)
        {
            results.Add(new("path.agent-dirs", Id, Category, "Windows", DiagnosticStatus.Warning,
                "Agent Binary Folder Not on PATH",
                $"{analysis.MissingAgentBinDirs.Length} runnable agent folder(s) are missing from persisted User/Machine PATH.",
                Details: string.Join("\n", analysis.MissingAgentBinDirs.Select(x => $"{x.AgentName}: {x.Directory} ({x.Path})")),
                Impact: "Launch Agent works using the full executable path, but typing the short command manually in a shell will fail until the folder is added to PATH.",
                CheckedAt: now,
                Remediations:
                [
                    new("add-verified-agent-dirs", DiagnosticRemediationKind.InternalRepair, "Fix PATH",
                        "Add the verified agent binary directories to User PATH and this Doctor process.", "Windows",
                        "Preserves existing PATH entries and Machine PATH. Saves an encrypted recovery snapshot before writing. Existing shell processes retain their inherited PATH.",
                        RequiresElevation: true, InvalidateCheckIds: [Id, "ai-agents", "terminal-integration"],
                        Apply: token => Task.Run(() => { token.ThrowIfCancellationRequested(); return DoctorPathRepair.AddAgentDirectories(analysis.MissingAgentBinDirs.Select(x => (x.Path, x.Directory)).ToArray()); }, token)),
                    new("add-agent-dir-manual", DiagnosticRemediationKind.ManualSteps,
                        "Add agent bin folder to User PATH",
                        "Add the agent's bin directory to your User PATH so commands also work directly by name in shells.",
                        "Windows", "Manual PATH configuration; preserves your custom environment.",
                        ManualSteps: analysis.MissingAgentBinDirs.Select(x => $"Add `{x.Directory}` to User PATH for {x.AgentName}.").Distinct().ToArray())
                ]));
        }

        return results;
    }
}

internal sealed class DependenciesCheck : IDiagnosticCheck
{
    public string Id => "dependencies";
    public DiagnosticCategory Category => DiagnosticCategory.Dependencies;
    public string Title => "Dependencies";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => true;

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var requirements = BuildAgentRequirements(context.Environment, context.AgentSnapshots);
        if (requirements.Count == 0)
        {
            return
            [
                new("deps.none", Id, Category, context.Environment, DiagnosticStatus.NotApplicable,
                    "Agent Dependencies",
                    "No installed AI agents with external runtime dependencies were found in this environment.",
                    Details: "Dependencies are evaluated dynamically based on installed agents and their installation methods.",
                    CheckedAt: DateTimeOffset.UtcNow)
            ];
        }
        return await DiagnosticService.EvaluateRequirementsCoreAsync(requirements, context, Id, ct).ConfigureAwait(false);
    }

    internal static List<DiagnosticRequirement> BuildAgentRequirements(string environment, IReadOnlyDictionary<string, AgentSnapshot> snapshots)
    {
        var list = new List<DiagnosticRequirement>();
        var npmUsers = new List<string>();
        bool claudeNativeOrWinGet = false;
        bool claudeNpm = false;

        foreach (var def in AgentCatalog.All)
        {
            if (!snapshots.TryGetValue(def.Id, out var snap)) continue;
            var runnable = snap.Installations.Where(i => i.Runnable).ToArray();
            if (runnable.Length == 0) continue;

            if (runnable.Any(i => i.Method == "npm"))
            {
                npmUsers.Add(def.Name);
                if (def.Id == "claude") claudeNpm = true;
            }
            if (def.Id == "claude" && runnable.Any(i => i.Method is "Native" or "WinGet"))
                claudeNativeOrWinGet = true;
        }

        if (npmUsers.Count > 0)
        {
            var who = string.Join(", ", npmUsers);
            list.Add(new("dep.node", "node", "Node.js", DependencyImportance.Required,
                $"Required to execute and manage npm-installed agents ({who}).", who, claudeNpm ? "18.0.0" : null));
            list.Add(new("dep.npm", "npm", "npm", DependencyImportance.Required,
                $"Required to update or reinstall npm-installed agents ({who}).", who));
        }
        else if (claudeNativeOrWinGet)
        {
            list.Add(new("dep.node.optional", "node", "Node.js", DependencyImportance.Optional,
                "Claude Code is installed without npm, so Node.js is optional.", "Claude Code (Native/WinGet)"));
        }

        if (snapshots.TryGetValue("claude", out var claudeSnap) && claudeSnap.Installations.Any(i => i.Runnable) && environment == "Windows")
        {
            list.Add(new("dep.git.claude", "git", "Git for Windows", DependencyImportance.Recommended,
                "Recommended by Claude Code on Windows for repository workflows and shell utilities.", "Claude Code"));
        }

        return list;
    }
}
