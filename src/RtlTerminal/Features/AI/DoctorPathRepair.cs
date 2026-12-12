using Microsoft.Win32;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace RtlTerminal.AI;

internal static class DoctorPathRepair
{
    internal sealed record Value(string Scope, string? Raw, RegistryValueKind Kind);
    internal static string? RemoveMissing(string? raw, IEnumerable<string> selected, Func<string, DirectoryAccessState> probe)
    {
        if (raw is null) return null;
        var allowed = new HashSet<string>(selected.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        return string.Join(";", raw.Split(';').Where(part =>
        {
            var expanded = Environment.ExpandEnvironmentVariables(part.Trim().Trim('"'));
            return !allowed.Contains(Normalize(expanded)) || probe(expanded) != DirectoryAccessState.Missing;
        }));
    }
    private static string Normalize(string path) => path.Trim().Trim('"').TrimEnd('\\', '/');
    private static RegistryKey Open(string scope, bool write) => scope == "User"
        ? Registry.CurrentUser.OpenSubKey("Environment", write) ?? throw new IOException("User environment key is unavailable.")
        : Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", write) ?? throw new IOException("Machine environment key is unavailable.");
    private static Value Read(string scope)
    {
        if (scope == "Process") return new(scope, Environment.GetEnvironmentVariable("PATH"), RegistryValueKind.String);
        using var key = Open(scope, false);
        var raw = key.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw is not null && raw is not string) throw new IOException("Unsupported PATH registry format.");
        return new(scope, (string?)raw, raw is null ? RegistryValueKind.String : key.GetValueKind("Path"));
    }
    private static void Write(Value value)
    {
        if (value.Scope == "Process") { Environment.SetEnvironmentVariable("PATH", value.Raw); return; }
        using var key = Open(value.Scope, true);
        if (value.Raw is null) key.DeleteValue("Path", false);
        else key.SetValue("Path", value.Raw, value.Kind);
        key.Flush();
    }
    internal static string Clean(string[] selected) => Change(v => v with { Raw = RemoveMissing(v.Raw, selected, DoctorToolProbe.ProbeDirectoryState) });

    internal static void PublishUserTools(string[] paths)
    {
        if (paths.Any(path => !File.Exists(path))) throw new IOException("Installed tool files could not be found.");
        var directories = paths.Select(path => Path.GetDirectoryName(path)!).ToArray();
        var user = Read("User");
        var process = Read("Process");
        Write(user with { Raw = PrioritizeDirectories(user.Raw, directories) });
        Write(process with { Raw = PrioritizeDirectories(process.Raw, directories) });
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 2, 1000, out _);
        ShellProfiles.ResetSearch();
    }

    internal static string PrioritizeDirectories(string? raw, IEnumerable<string> directories)
    {
        var added = directories.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var normalized = added.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(";", added.Concat((raw ?? "").Split(';').Where(part => part.Length > 0 &&
            !normalized.Contains(Normalize(Environment.ExpandEnvironmentVariables(part))))));
    }
    internal static string AddAgentDirectories((string Path, string Directory)[] targets, bool prepend = false) => Change(value =>
    {
        if (value.Scope == "Machine") return value;
        var raw = value.Raw;
        foreach (var target in targets)
        {
            if (!File.Exists(target.Path) || !string.Equals(System.IO.Path.GetDirectoryName(target.Path), target.Directory, StringComparison.OrdinalIgnoreCase) ||
                DoctorToolProbe.ProbeDirectoryState(target.Directory) != DirectoryAccessState.Exists)
                throw new IOException("An agent installation changed. Recheck before adding its PATH entry.");
            if (prepend) continue; // Validate every executable before publishing the shared directories below.
            if (DoctorToolProbe.SplitPath(raw).Any(p => string.Equals(Normalize(p), Normalize(target.Directory), StringComparison.OrdinalIgnoreCase))) continue;
            raw = string.IsNullOrEmpty(raw) ? target.Directory : raw + (raw.EndsWith(';') ? "" : ";") + target.Directory;
        }
        return value with { Raw = prepend ? PrioritizeDirectories(value.Raw, targets.Select(t => t.Directory)) : raw };
    });

    private static string Change(Func<Value, Value> transform)
    {
        if (!DoctorRepairCommands.IsAdministrator()) throw new UnauthorizedAccessException("Administrator access is required.");
        var before = new[] { Read("User"), Read("Machine"), Read("Process") };
        var after = before.Select(transform).ToArray();
        if (before.SequenceEqual(after)) return "PATH already matches this repair. No changes were made.";
        // Commit and decrypt-verify a complete encrypted snapshot before any mutation.
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "DoctorRecovery");
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("Recovery directory cannot be a symbolic link.");
        var sid = WindowsIdentity.GetCurrent().User ?? throw new UnauthorizedAccessException();
        var acl = new DirectorySecurity(); acl.SetOwner(sid); acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(directory).SetAccessControl(acl);
        using var operationLock = new FileStream(Path.Combine(directory, "operation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var backup = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".dpapi");
        var encrypted = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(before), null, DataProtectionScope.CurrentUser);
        var temp = backup + ".tmp";
        try { File.WriteAllBytes(temp, encrypted); File.Move(temp, backup); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        var verified = JsonSerializer.Deserialize<Value[]>(ProtectedData.Unprotect(File.ReadAllBytes(backup), null, DataProtectionScope.CurrentUser));
        if (verified is null || !before.SequenceEqual(verified)) throw new IOException("PATH backup could not be verified. No changes made.");
        var applied = new List<int>();
        try
        {
            for (var i = 0; i < before.Length; i++)
            {
                if (before[i] == after[i]) continue;
                if (Read(before[i].Scope) != before[i]) throw new IOException("PATH changed during repair. Recheck before retrying.");
                // A folder may have been recreated while the snapshot was being saved.
                if (transform(before[i]) != after[i])
                    throw new IOException("A PATH directory changed during repair. Recheck before retrying.");
                applied.Add(i); Write(after[i]);
                if (Read(after[i].Scope) != after[i]) throw new IOException("PATH repair verification failed.");
            }
        }
        catch
        {
            foreach (var i in applied.AsEnumerable().Reverse())
                if (Read(after[i].Scope) == after[i]) Write(before[i]);
            throw;
        }
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 2, 1000, out _);
        ShellProfiles.ResetSearch();
        foreach (var old in new DirectoryInfo(directory).GetFiles("*.dpapi").OrderByDescending(f => f.Name).Skip(10)) old.Delete();
        return "Requested PATH changes were saved and verified. Existing terminal processes keep their inherited PATH. Encrypted recovery snapshot: " + backup;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}
