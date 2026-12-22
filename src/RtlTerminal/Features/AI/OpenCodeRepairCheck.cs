using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace RtlTerminal.AI;

internal sealed class OpenCodeRepairCheck : IDiagnosticCheck
{
    public string Id => "opencode-repair";
    public DiagnosticCategory Category => DiagnosticCategory.AiAgents;
    public string Title => "OpenCode installation";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => environment == "Windows";

    public Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var npmPrefix = OpenCodeRepair.DefaultNpmPrefix();
        var inspection = OpenCodeRepair.Inspect(npmPrefix, context.AgentSnapshots.GetValueOrDefault("opencode"));
        if (!inspection.HasAnyState) return Task.FromResult<IReadOnlyList<DiagnosticResult>>([]);

        if (!inspection.Broken)
        {
            return Task.FromResult<IReadOnlyList<DiagnosticResult>>([
                new("opencode.repair", Id, Category, "Windows", DiagnosticStatus.Passed,
                    Title, UiText.Get("OpenCode installation is healthy."),
                    AffectedComponent: "OpenCode", CheckedAt: DateTimeOffset.UtcNow, TargetPath: inspection.ShimPath ?? npmPrefix)
            ]);
        }

        var reasons = new List<string>();
        if (inspection.MissingCommand)
            reasons.Add(UiText.Get("OpenCode command is missing after an incomplete update."));
        if (inspection.OrphanShims.Length > 0)
            reasons.Add(UiText.Format("Found {0} leftover OpenCode temporary shim file(s).", inspection.OrphanShims.Length));
        if (inspection.OrphanDirectories.Length > 0)
            reasons.Add(UiText.Format("Found {0} leftover OpenCode temporary package folder(s).", inspection.OrphanDirectories.Length));

        var details = new List<string>(reasons);
        foreach (var path in inspection.OrphanShims.Concat(inspection.OrphanDirectories).Take(10))
            details.Add(path);

        var actions = new List<DiagnosticRemediation>
        {
            new("repair-opencode", DiagnosticRemediationKind.InternalRepair,
                "Repair & install OpenCode",
                UiText.Get("Clean incomplete OpenCode update leftovers and install the latest @opencode/cli via npm."),
                "Windows",
                UiText.Get("Close all OpenCode sessions first. Only leftover npm temporary files are removed; your OpenCode config and skills are untouched."),
                DocsUrl: "https://opencode.ai/docs/",
                InvalidateCheckIds: [Id, "ai-agents"],
                RefreshAgents: true,
                Apply: token => Task.Run(() => OpenCodeRepair.RepairAsync(npmPrefix, token), token)),
            new("opencode-repair-help", DiagnosticRemediationKind.Documentation, "Official documentation",
                "OpenCode installation", "Windows", "", DocsUrl: "https://opencode.ai/docs/")
        };

        var status = inspection.MissingCommand ? DiagnosticStatus.Failed : DiagnosticStatus.Warning;
        return Task.FromResult<IReadOnlyList<DiagnosticResult>>([
            new("opencode.repair", Id, Category, "Windows", status,
                Title, UiText.Get(inspection.MissingCommand ? "OpenCode is broken or missing after an incomplete update." : "Leftover OpenCode temporary update files were found."),
                Details: string.Join(Environment.NewLine, details),
                Impact: UiText.Get("Incomplete npm updates can leave OpenCode missing from PATH or block future updates."),
                AffectedComponent: "OpenCode",
                CheckedAt: DateTimeOffset.UtcNow,
                TargetPath: npmPrefix,
                Remediations: actions.ToArray())
        ]);
    }
}

internal sealed record OpenCodeInspection(
    bool HasAnyState,
    bool Broken,
    bool MissingCommand,
    string? ShimPath,
    string[] OrphanShims,
    string[] OrphanDirectories);

internal static class OpenCodeRepair
{
    private static readonly Regex OrphanShimPattern = new(@"^\.opencode2?(?:\.(?:cmd|ps1))?-[A-Za-z0-9]{6,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OrphanScopedDirPattern = new(@"^\.cli-[A-Za-z0-9]{6,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OrphanLegacyDirPattern = new(@"^\.opencode-ai-[A-Za-z0-9]{6,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string DefaultNpmPrefix() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");

    internal static OpenCodeInspection Inspect(string npmPrefix, AgentSnapshot? snapshot = null)
    {
        var shimPath = Path.Combine(npmPrefix, "opencode.cmd");
        var hasShim = File.Exists(shimPath) && !CodexDaemonRepair.IsLink(shimPath);
        var hasRunnable = snapshot?.Installations.Any(i => i.Runnable) == true;
        var scopedPkgDir = Path.Combine(npmPrefix, "node_modules", "@opencode", "cli");
        var legacyPkgDir = Path.Combine(npmPrefix, "node_modules", "opencode-ai");
        var hasPkgDir = Directory.Exists(scopedPkgDir) || Directory.Exists(legacyPkgDir);

        var orphanShims = new List<string>();
        var orphanDirs = new List<string>();

        if (Directory.Exists(npmPrefix) && !CodexDaemonRepair.IsLink(npmPrefix))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(npmPrefix))
                {
                    if (OrphanShimPattern.IsMatch(Path.GetFileName(file)) && !CodexDaemonRepair.IsLink(file))
                        orphanShims.Add(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

            var nodeModules = Path.Combine(npmPrefix, "node_modules");
            if (Directory.Exists(nodeModules) && !CodexDaemonRepair.IsLink(nodeModules))
            {
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(nodeModules))
                    {
                        if (OrphanLegacyDirPattern.IsMatch(Path.GetFileName(dir)) && !CodexDaemonRepair.IsLink(dir))
                            orphanDirs.Add(dir);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

                var scopeDir = Path.Combine(nodeModules, "@opencode");
                if (Directory.Exists(scopeDir) && !CodexDaemonRepair.IsLink(scopeDir))
                {
                    try
                    {
                        foreach (var dir in Directory.EnumerateDirectories(scopeDir))
                        {
                            if (OrphanScopedDirPattern.IsMatch(Path.GetFileName(dir)) && !CodexDaemonRepair.IsLink(dir))
                                orphanDirs.Add(dir);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
        }

        var hasAnyState = hasShim || hasRunnable || hasPkgDir || orphanShims.Count > 0 || orphanDirs.Count > 0;
        var missingCommand = !hasShim && !hasRunnable && (hasPkgDir || orphanShims.Count > 0 || orphanDirs.Count > 0);
        var broken = missingCommand || orphanShims.Count > 0 || orphanDirs.Count > 0;
        return new(hasAnyState, broken, missingCommand, hasShim ? shimPath : null,
            orphanShims.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            orphanDirs.Order(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    internal static async Task<string> RepairAsync(
        string npmPrefix,
        CancellationToken ct,
        Func<bool>? openCodeRunning = null,
        Func<string, string[], CancellationToken, Task<(int Code, string Text)>>? runProcess = null)
    {
        openCodeRunning ??= AnyOpenCodeRunning;
        if (openCodeRunning())
            throw new IOException(UiText.Get("Close all OpenCode sessions before repairing."));

        npmPrefix = Path.GetFullPath(npmPrefix);
        CodexDaemonRepair.NoLinks(npmPrefix);
        var inspection = Inspect(npmPrefix);

        var removedFiles = 0;
        foreach (var file in inspection.OrphanShims)
        {
            ct.ThrowIfCancellationRequested();
            if (!OrphanShimPattern.IsMatch(Path.GetFileName(file)) || CodexDaemonRepair.IsLink(file)) continue;
            File.Delete(file);
            removedFiles++;
        }

        var removedDirs = 0;
        foreach (var dir in inspection.OrphanDirectories)
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(dir);
            if (!(OrphanScopedDirPattern.IsMatch(name) || OrphanLegacyDirPattern.IsMatch(name)) || CodexDaemonRepair.IsLink(dir)) continue;
            Directory.Delete(dir, true);
            removedDirs++;
        }

        if (runProcess is null)
        {
            var npm = AgentProcesses.Find("npm").FirstOrDefault();
            if (npm is null)
                throw new IOException(UiText.Get("npm is missing. Install npm first, then retry repairing OpenCode."));
            runProcess = async (exe, args, token) =>
            {
                var r = await AgentProcesses.RunAsync(exe, args, token).ConfigureAwait(false);
                return (r.Code, r.Text);
            };
        }

        var npmExe = AgentProcesses.Find("npm").FirstOrDefault() ?? "npm";
        using var installTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        installTimeout.CancelAfter(TimeSpan.FromMinutes(3));
        var install = await runProcess(npmExe, ["install", "--global", "@opencode/cli@latest"], installTimeout.Token).ConfigureAwait(false);
        if (install.Code != 0)
            throw new IOException(UiText.Get("OpenCode installation failed. Close any running terminals using OpenCode and try again."));

        var shim = Path.Combine(npmPrefix, "opencode.cmd");
        var verifyExe = File.Exists(shim) ? shim : AgentProcesses.Find("opencode").FirstOrDefault();
        string? version = null;
        if (verifyExe is not null)
        {
            var verify = await runProcess(verifyExe, ["--version"], ct).ConfigureAwait(false);
            if (verify.Code == 0)
            {
                var match = Regex.Match(verify.Text, @"\b\d+\.\d+\.\d+(?:[-+][\w.-]+)?\b");
                if (match.Success) version = match.Value;
            }
        }

        var summary = new List<string>
        {
            version is not null
                ? UiText.Format("OpenCode {0} repaired and installed.", version)
                : UiText.Get("OpenCode repaired and installed. Open a new terminal tab to use it.")
        };
        if (removedFiles + removedDirs > 0)
            summary.Add(UiText.Format("Cleaned {0} leftover temporary item(s).", removedFiles + removedDirs));
        return string.Join(Environment.NewLine, summary);
    }

    internal static bool AnyOpenCodeRunning()
    {
        var processes = Process.GetProcessesByName("opencode");
        try { return processes.Length > 0; }
        finally { foreach (var p in processes) p.Dispose(); }
    }
}
