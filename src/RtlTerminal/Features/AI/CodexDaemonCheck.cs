using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace RtlTerminal.AI;

internal sealed class CodexDaemonCheck : IDiagnosticCheck
{
    public string Id => "codex-daemon";
    public DiagnosticCategory Category => DiagnosticCategory.Configuration;
    public string Title => "Codex background server";
    public bool DeepOnly => false;
    public bool SupportsEnvironment(string environment) => environment == "Windows";

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync(DiagnosticContext context, CancellationToken ct)
    {
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        var current = Path.Combine(home, "packages", "app-server-daemon", "current");
        var daemonStateDir = Path.Combine(home, "app-server-daemon");
        var controlDir = Path.Combine(home, "app-server-control");
        var source = CodexDaemonRepair.FindInstalledPackage(context.AgentSnapshots.GetValueOrDefault("codex"));
        var linked = CodexDaemonRepair.IsLink(current);
        var exists = Directory.Exists(current) || linked;
        var daemonConfigured = exists || Directory.Exists(daemonStateDir) || Directory.Exists(controlDir);
        if (!daemonConfigured) return [];
        var missingBinary = !File.Exists(Path.Combine(current, "bin", "codex.exe"));
        var stalePids = !CodexDaemonRepair.AnyCodexRunning() ? CodexDaemonRepair.FindStalePidFiles(home) : [];
        var broken = linked || missingBinary || stalePids.Length > 0;
        var reasons = new List<string>();
        if (linked) reasons.Add(UiText.Get("The Codex server folder uses a link or mount point that Windows may block."));
        if (missingBinary) reasons.Add(UiText.Get("The Codex background server executable is missing."));
        if (stalePids.Length > 0) reasons.Add(UiText.Get("Stale Codex server PID files were found while Codex is not running."));
        string? details = reasons.Count > 0 ? string.Join(Environment.NewLine, reasons) : null;
        if (!broken && context.Mode == DiagnosticScanMode.Deep)
        {
            var probe = await DoctorToolProbe.RunProcessBoundedAsync(Path.Combine(current, "bin", "codex.exe"),
                ["app-server", "daemon", "version"], context.WorkingDirectory, ct).ConfigureAwait(false);
            // Read only. A daemon version query does not repair or restart it.
            broken = !probe.TimedOut && probe.Code != 0;
            if (probe.TimedOut) return [new("codex.daemon", Id, Category, "Windows", DiagnosticStatus.Unknown,
                Title, UiText.Get("Codex server verification timed out."), CheckedAt: DateTimeOffset.UtcNow)];
            details = broken ? UiText.Get("Codex could not query its background server. Close Codex before repairing.") : null;
        }
        var actions = new List<DiagnosticRemediation>();
        if (broken && source is not null)
        {
            var inspected = CodexDaemonRepair.Inspect(source);
            actions.Add(new("repair-codex-daemon", DiagnosticRemediationKind.InternalRepair,
                "Repair Codex server", UiText.Get("Rebuild the Codex server from the installed CLI package."),
                "Windows", UiText.Get("Close all Codex sessions first. The previous server is kept as a backup, stale PID/socket files are cleared, and user settings, auth, and chat history are untouched. This pins the server to the installed CLI version."),
                DocsUrl: "https://developers.openai.com/codex/cli/reference/",
                InvalidateCheckIds: [Id], RefreshAgents: false,
                Apply: token => Task.Run(() => CodexDaemonRepair.RepairAsync(home, source, inspected, token), token)));
            var detailLines = new List<string>();
            if (!string.IsNullOrWhiteSpace(details)) detailLines.Add(details);
            detailLines.Add($"{UiText.Get("Source")}: {source}");
            detailLines.Add($"{UiText.Get("Destination")}: {current}");
            detailLines.Add($"{UiText.Get("Version")}: {inspected.Version}");
            detailLines.Add($"{UiText.Get("Backup")}: {current}.rtl-backup-<id>");
            details = string.Join(Environment.NewLine, detailLines);
        }
        actions.Add(new("codex-daemon-help", DiagnosticRemediationKind.Documentation, "Official documentation",
            "Codex background server", "Windows", "", DocsUrl: "https://developers.openai.com/codex/cli/reference/"));
        return [new("codex.daemon", Id, Category, "Windows", broken ? DiagnosticStatus.Warning : DiagnosticStatus.Passed,
            Title, UiText.Get(broken ? "Codex server files need verification or repair." : "Codex server files are available."),
            Details: details, Impact: UiText.Get("If Codex cannot start, codex --no-daemon can run it without the shared server."),
            AffectedComponent: "Codex", CheckedAt: DateTimeOffset.UtcNow, TargetPath: current, Remediations: actions.ToArray())];
    }
}

internal sealed record CodexPackageIdentity(string Version, string Target, string ExecutableHash);

internal static class CodexDaemonRepair
{
    private const long MaximumPackageBytes = 1024L * 1024 * 1024;
    internal static bool IsLink(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static string? FindInstalledPackage(AgentSnapshot? snapshot)
    {
        var target = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "aarch64-pc-windows-msvc" : "x86_64-pc-windows-msvc";
        foreach (var path in (snapshot?.Installations.Select(i => i.Path) ?? []).Concat(AgentProcesses.Find("codex")).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(path)!;
            var candidates = new List<string>();
            if (Path.GetFileName(path).Equals("codex.exe", StringComparison.OrdinalIgnoreCase))
                candidates.Add(Path.GetDirectoryName(directory)!);
            if (Path.GetFileName(path).Equals("codex.cmd", StringComparison.OrdinalIgnoreCase))
            {
                var platformPackage = "codex-win32-" + (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64");
                candidates.Add(Path.Combine(directory, "node_modules", "@openai", "codex", "node_modules", "@openai", platformPackage, "vendor", target));
                candidates.Add(Path.Combine(directory, "node_modules", "@openai", platformPackage, "vendor", target));
            }
            foreach (var candidate in candidates)
            {
                try
                {
                    Inspect(candidate, hashExecutable: false);
                    // An installed provider package must be separate from the daemon cache.
                    if (!candidate.Contains("app-server-daemon", StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(candidate);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
            }
        }
        return null;
    }

    internal static CodexPackageIdentity Inspect(string root, bool hashExecutable = true)
    {
        NoLinks(root);
        var manifest = Path.Combine(root, "codex-package.json");
        NoLinks(manifest);
        Require(File.Exists(manifest) && new FileInfo(manifest).Length <= 64 * 1024);
        using var json = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var data = json.RootElement;
        var version = data.GetProperty("version").GetString() ?? "";
        var target = data.GetProperty("target").GetString() ?? "";
        Require(data.GetProperty("layoutVersion").GetInt32() == 1 &&
            data.GetProperty("variant").GetString() == "codex" &&
            data.GetProperty("entrypoint").GetString() == "bin/codex.exe" &&
            data.GetProperty("resourcesDir").GetString() == "codex-resources" &&
            data.GetProperty("pathDir").GetString() == "codex-path" &&
            Version.TryParse(version, out _) && target is "x86_64-pc-windows-msvc" or "aarch64-pc-windows-msvc");
        var executable = Path.Combine(root, "bin", "codex.exe");
        NoLinks(executable);
        Require(File.Exists(executable) && new FileInfo(executable).Length is > 2 and <= MaximumPackageBytes &&
            Directory.Exists(Path.Combine(root, "codex-resources")) && Directory.Exists(Path.Combine(root, "codex-path")));
        using var file = File.OpenRead(executable);
        Require(file.ReadByte() == 'M' && file.ReadByte() == 'Z');
        file.Position = 0;
        return new(version, target, hashExecutable ? Convert.ToHexString(SHA256.HashData(file)) : "");
    }

    internal static async Task<string> RepairAsync(string home, string source, CodexPackageIdentity approved, CancellationToken ct,
        Func<bool>? codexRunning = null, Action<string>? checkpoint = null)
    {
        codexRunning ??= AnyCodexRunning;
        Require(!codexRunning(), "Close all Codex sessions and stop its server before repairing.");
        home = Path.GetFullPath(home);
        source = Path.GetFullPath(source);
        NoLinks(home);
        Require(Path.IsPathFullyQualified(home) && new DirectoryInfo(home).Parent is not null);
        var parent = Path.Combine(home, "packages", "app-server-daemon");
        Require(!source.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !parent.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !source.Equals(parent, StringComparison.OrdinalIgnoreCase));
        NoLinks(parent);
        Require(approved == Inspect(source), "The installed Codex package changed. Recheck before repairing.");
        Directory.CreateDirectory(parent);
        using var lease = new FileStream(Path.Combine(parent, ".rtl-repair.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var id = Guid.NewGuid().ToString("N");
        var current = Path.Combine(parent, "current");
        var stage = Path.Combine(parent, ".rtl-stage-" + id);
        var backup = Path.Combine(parent, "current.rtl-backup-" + id);
        var oldFingerprint = Fingerprint(current);
        var movedOld = false;
        var published = false;
        var committed = false;
        Directory.CreateDirectory(stage);
        try
        {
            var files = Inventory(source);
            Directory.CreateDirectory(Path.Combine(stage, "codex-path"));
            Directory.CreateDirectory(Path.Combine(stage, "codex-resources"));
            foreach (var relative in files)
            {
                ct.ThrowIfCancellationRequested();
                var input = Path.Combine(source, relative);
                NoLinks(input);
                var output = Path.Combine(stage, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await using var from = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
                await using var to = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                await from.CopyToAsync(to, ct).ConfigureAwait(false);
                await to.FlushAsync(ct).ConfigureAwait(false);
                to.Flush(true);
            }
            Require(approved == Inspect(stage));
            foreach (var relative in files)
            {
                ct.ThrowIfCancellationRequested();
                NoLinks(Path.Combine(source, relative));
                using var from = File.OpenRead(Path.Combine(source, relative));
                using var to = File.OpenRead(Path.Combine(stage, relative));
                Require(SHA256.HashData(from).SequenceEqual(SHA256.HashData(to)));
            }
            Require(files.SequenceEqual(Inventory(source), StringComparer.OrdinalIgnoreCase));
            Require(approved == Inspect(source) && oldFingerprint == Fingerprint(current));
            Require(!codexRunning(), "Close all Codex sessions and stop its server before repairing.");
            NoLinks(parent);
            NoLinks(stage);
            var journal = Path.Combine(parent, ".rtl-repair-" + id + ".json");
            await File.WriteAllTextAsync(journal, JsonSerializer.Serialize(new { current, stage, backup, approved.Version, approved.ExecutableHash }), ct).ConfigureAwait(false);
            checkpoint?.Invoke("prepared");
            ct.ThrowIfCancellationRequested();
            if (oldFingerprint is not null) { Directory.Move(current, backup); movedOld = true; }
            checkpoint?.Invoke("backup");
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage, current);
            published = true;
            checkpoint?.Invoke("publish");
            Require(!IsLink(current) && approved == Inspect(current));
            ct.ThrowIfCancellationRequested();
            committed = true;
            var cleaned = CleanStaleRuntimeFiles(home);
            var summary = new List<string> { UiText.Get("Codex server package repaired. Start a new Codex session.") };
            if (movedOld) summary.Add($"{UiText.Get("Backup")}: {backup}");
            if (cleaned > 0) summary.Add(UiText.Format("Cleared {0} stale server runtime file(s).", cleaned));
            return string.Join(Environment.NewLine, summary);
        }
        catch
        {
            if (!committed)
            {
                if (published) { NoLinks(current); Directory.Move(current, stage); }
                if (movedOld) Directory.Move(backup, current);
            }
            throw;
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                NoLinks(stage);
                Inventory(stage);
                Directory.Delete(stage, true);
            }
        }
    }

    private static string? Fingerprint(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            Require((attributes & FileAttributes.Directory) != 0);
            var directory = new DirectoryInfo(path);
            return attributes + "|" + directory.CreationTimeUtc.Ticks + "|" + directory.LastWriteTimeUtc.Ticks + "|" + directory.LinkTarget;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static void NoLinks(string path)
    {
        for (var item = Path.GetFullPath(path); item is not null; item = Path.GetDirectoryName(item))
            Require(!IsLink(item), "Linked repair paths require manual review.");
    }

    private static string[] Inventory(string root)
    {
        var files = new List<string>();
        var queue = new Queue<string>();
        queue.Enqueue(root);
        long bytes = 0;
        var entries = 0;
        while (queue.TryDequeue(out var directory))
        {
            NoLinks(directory);
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                NoLinks(path);
                Require(++entries <= 2048, "The Codex package exceeds the repair limits.");
                if (Directory.Exists(path)) queue.Enqueue(path);
                else
                {
                    bytes = checked(bytes + new FileInfo(path).Length);
                    Require(bytes <= MaximumPackageBytes, "The Codex package exceeds the repair limits.");
                    files.Add(Path.GetRelativePath(root, path));
                }
            }
        }
        return files.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static readonly string[] StalePidFileNames =
        ["daemon.pid", "daemon-updater.pid", "app-server.pid", "app-server-updater.pid"];

    private const uint IoReparseTagAfUnix = 0x80000023;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WIN32_FIND_DATAW
    {
        public uint dwFileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint dwReserved0;
        public uint dwReserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
        public string cAlternateFileName;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFileW(string fileName, out WIN32_FIND_DATAW findFileData);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindClose(IntPtr findHandle);

    internal static string[] FindStalePidFiles(string home)
    {
        var daemonDir = Path.Combine(home, "app-server-daemon");
        if (!Directory.Exists(daemonDir) || IsLink(daemonDir)) return [];
        var found = new List<string>();
        foreach (var name in StalePidFileNames)
        {
            var path = Path.Combine(daemonDir, name);
            if (File.Exists(path) && !IsLink(path)) found.Add(path);
        }
        return found.ToArray();
    }

    private static int CleanStaleRuntimeFiles(string home)
    {
        var removed = 0;
        var daemonDir = Path.Combine(home, "app-server-daemon");
        if (Directory.Exists(daemonDir) && !IsLink(daemonDir))
        {
            foreach (var name in StalePidFileNames)
                if (TryDeleteSafeRuntimeFile(Path.Combine(daemonDir, name), allowUnixSocket: false)) removed++;
            if (TryDeleteSafeRuntimeFile(Path.Combine(daemonDir, "daemon-updater.sock"), allowUnixSocket: true)) removed++;
        }
        var controlDir = Path.Combine(home, "app-server-control");
        if (Directory.Exists(controlDir) && !IsLink(controlDir))
        {
            if (TryDeleteSafeRuntimeFile(Path.Combine(controlDir, "app-server-control.sock"), allowUnixSocket: true)) removed++;
        }
        return removed;
    }

    private static bool TryDeleteSafeRuntimeFile(string path, bool allowUnixSocket)
    {
        try
        {
            var handle = FindFirstFileW(path, out var data);
            if (handle == InvalidHandleValue) return false;
            FindClose(handle);
            var attrs = (FileAttributes)data.dwFileAttributes;
            if ((attrs & FileAttributes.Directory) != 0) return false;
            if ((attrs & FileAttributes.ReparsePoint) != 0 && (!allowUnixSocket || data.dwReserved0 != IoReparseTagAfUnix))
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool AnyCodexRunning()
    {
        foreach (var name in new[] { "codex", "codex-code-mode-host", "codex-command-runner", "codex-windows-sandbox-setup", "codex-exec-server" })
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length > 0) return true; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }

    private static void Require(bool condition, string message = "The Codex runtime package could not be verified.")
    {
        if (!condition) throw new IOException(UiText.Get(message));
    }
}
