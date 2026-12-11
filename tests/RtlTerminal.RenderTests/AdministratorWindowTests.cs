using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckAdministratorWindow()
    {
        // Inspect launch plans and simulate ShellExecute outcomes; never request UAC in tests.
        var executable = Environment.ProcessPath!;
        var start = ProcessPrivileges.ElevatedWindowStartInfo(executable);
        if (!start.UseShellExecute || start.Verb != "runas" || start.FileName != executable ||
            start.WorkingDirectory != AppContext.BaseDirectory || start.Arguments.Length != 0)
            throw new Exception("Administrator launch must use ShellExecute/runas without replaying process arguments.");
        var hosted = ProcessPrivileges.ElevatedWindowStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"));
        if (hosted.ArgumentList.Count != 0) throw new Exception("Apphost launch must not inherit helper flags.");
        var root = Path.Combine(Path.GetTempPath(), "rtl-elevation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var dotnet = Path.Combine(root, "dotnet.exe");
            File.WriteAllBytes(dotnet, []);
            var application = typeof(App).Assembly.Location;
            var frameworkLaunch = ProcessPrivileges.ElevatedWindowStartInfo(dotnet, application);
            if (frameworkLaunch.ArgumentList.Count != 1 || frameworkLaunch.ArgumentList[0] != application)
                throw new Exception("Framework-dependent launch must pass only the application DLL as a quoted argument.");
            try { ProcessPrivileges.ElevatedWindowStartInfo("relative.exe"); throw new Exception("Relative executable accepted."); }
            catch (IOException) { }
            try { ProcessPrivileges.ElevatedWindowStartInfo(dotnet, Path.Combine(root, "missing.dll")); throw new Exception("Missing DLL accepted."); }
            catch (IOException) { }
        }
        finally { Directory.Delete(root, true); }
        if (ProcessPrivileges.OpenElevatedWindow(_ => true) != ElevatedWindowResult.Started ||
            ProcessPrivileges.OpenElevatedWindow(_ => false) != ElevatedWindowResult.Failed ||
            ProcessPrivileges.OpenElevatedWindow(_ => throw new Win32Exception(1223)) != ElevatedWindowResult.Cancelled ||
            ProcessPrivileges.OpenElevatedWindow(_ => throw new Win32Exception(5)) != ElevatedWindowResult.Failed)
            throw new Exception("Elevation must distinguish success, UAC cancellation, and launch errors.");
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark);
        var language = UiText.Current;
        var window = new MainWindow();
        try
        {
            var item = (MenuItem)window.FindName("RunAsAdministratorMenuItem");
            foreach (var target in new[] { UiLanguage.English, UiLanguage.Persian, UiLanguage.Arabic })
            {
                UiText.Select(target, persist: false);
                if (!Equals(item.Header, UiText.Get("Run as administrator")) || !item.IsEnabled || item.Parent is not MenuItem)
                    throw new Exception("File menu administrator action must be available and localized.");
            }
        }
        finally { window.Close(); UiText.Select(language, persist: false); }
        Console.WriteLine("PASS administrator File action, localization, apphost/DLL plans, no inherited flags, UAC cancellation and launch failure");
    }
}
