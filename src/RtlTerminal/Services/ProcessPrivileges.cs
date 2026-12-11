using System.Security.Principal;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace RtlTerminal;

internal enum ElevatedWindowResult { Started, Cancelled, Failed }

public static class ProcessPrivileges
{
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // Start a fresh application instance; never replay helper/worker or shell arguments.
    internal static ProcessStartInfo ElevatedWindowStartInfo(string? executable = null, string? application = null)
    {
        executable ??= Environment.ProcessPath;
        if (string.IsNullOrEmpty(executable) || !Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new IOException("The application executable could not be located.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = AppContext.BaseDirectory,
            WindowStyle = ProcessWindowStyle.Normal
        };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            application ??= typeof(App).Assembly.Location;
            if (!Path.IsPathFullyQualified(application) || !File.Exists(application))
                throw new IOException("The application assembly could not be located.");
            start.ArgumentList.Add(application);
        }
        return start;
    }

    internal static ElevatedWindowResult OpenElevatedWindow(Func<ProcessStartInfo, bool>? launch = null)
    {
        try
        {
            launch ??= start => { using var process = Process.Start(start); return process is not null; };
            return launch(ElevatedWindowStartInfo()) ? ElevatedWindowResult.Started : ElevatedWindowResult.Failed;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return ElevatedWindowResult.Cancelled; }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Elevated window launch failed: {0}", ex.GetType().Name);
            return ElevatedWindowResult.Failed;
        }
    }
}
