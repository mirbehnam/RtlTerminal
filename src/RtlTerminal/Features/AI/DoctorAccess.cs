using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace RtlTerminal.AI;

internal enum DoctorAccessResult { Allowed, Relaunched, Cancelled, Failed }

/// <summary>Doctor access boundary: a non-admin process can only launch an elevated instance.</summary>
internal static class DoctorAccess
{
    internal const string Argument = "--ai-setup-doctor";
    internal static ProcessStartInfo StartInfo()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrEmpty(executable) || !Path.IsPathFullyQualified(executable))
            throw new IOException("The application executable could not be located.");
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory, WindowStyle = ProcessWindowStyle.Normal };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var application = Path.Combine(AppContext.BaseDirectory, "RtlTerminal.dll");
            if (!File.Exists(application)) throw new IOException("The application assembly could not be located.");
            start.ArgumentList.Add(application);
        }
        start.ArgumentList.Add(Argument);
        return start;
    }
    internal static DoctorAccessResult Request(bool elevated, Func<ProcessStartInfo, bool>? launch = null)
    {
        if (elevated) return DoctorAccessResult.Allowed;
        try
        {
            launch ??= start => { using var process = Process.Start(start); return process is not null; };
            return launch(StartInfo()) ? DoctorAccessResult.Relaunched : DoctorAccessResult.Failed;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return DoctorAccessResult.Cancelled; }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Doctor elevation failed: {0}", ex.GetType().Name);
            return DoctorAccessResult.Failed;
        }
    }
}
