using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckBrowseDirectory()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Check(bool ok, string reason) { if (!ok) throw new Exception("Browse: " + reason); }
        static object? Call(MainWindow window, string name, params object?[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        static object? Get(object obj, string property) => obj.GetType().GetProperty(property)!.GetValue(obj);

        var root = Path.Combine(Path.GetTempPath(), "rtl-browse-" + Guid.NewGuid().ToString("N"));
        var destination = Path.Combine(root, "Picked Folder");
        var current = Path.Combine(root, "Current");
        foreach (var directory in new[] { destination, current }) Directory.CreateDirectory(directory);

        // A picked path is normalized like recorded history: fully qualified, no trailing separator.
        Check(FolderBrowser.Normalize(destination + Path.DirectorySeparatorChar) == destination,
            "A selected folder must lose its trailing separator.");
        Check(FolderBrowser.Normalize("relative\\folder") is null, "A relative selection must be rejected.");
        Check(FolderBrowser.Normalize(destination + "\0") is null, "Control characters must be rejected.");
        Check(FolderBrowser.Normalize("") is null && FolderBrowser.Normalize(null) is null,
            "Empty selections must be ignored.");

        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        UiText.Select(UiLanguage.English, persist: false);
        AppTheme.Apply(AppThemeKind.Dark);
        CheckDelayedOutputReader();

        // The browse entries exist in all three entry points, in the documented positions.
        var registry = @"Software\RtlTerminal.Tests\Browse-" + Guid.NewGuid().ToString("N");
        var window = new MainWindow(new DirectoryHistoryStore(registry));
        var ownedProcesses = new List<System.Diagnostics.Process>();
        void TrackProcess(object pane)
        {
            if (Get(pane, "Session") is not ConPtySession session) return;
            var info = typeof(ConPtySession).GetField("_processInfo", flags)!.GetValue(session)!;
            var id = (int)info.GetType().GetField("dwProcessId")!.GetValue(info)!;
            var process = System.Diagnostics.Process.GetProcessById(id);
            _ = process.Handle; // Retain this exact process, even if its PID is later reused.
            ownedProcesses.Add(process);
        }
        try
        {
            Check(window.FindName("StartupBrowseButton") is Button { IsEnabled: true }, "The startup chooser must offer a browse action.");
            var stay = (FrameworkElement)window.FindName("StartupStayButton");
            var browse = (FrameworkElement)window.FindName("StartupBrowseButton");
            var picker = (Panel)window.FindName("StartupDirectoryPicker");
            Check(stay.Parent is Panel stayHost && ReferenceEquals(browse.Parent, stayHost) && Grid.GetRow(stayHost) == 1,
                "Browse must sit beside Stay above the recent directories.");
            Check(picker.Children.Count > 0, "The startup chooser must keep its layout.");

            var fileMenu = (MenuItem)((Menu)window.FindName("MainMenu")).Items[0];
            var openItem = fileMenu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, UiText.Get("Open _directory...")));
            Check(openItem is not null, "File must offer Open directory between the Explorer action and the separator.");
            Check(fileMenu.Items.OfType<MenuItem>().ToList().IndexOf(openItem!) == 1,
                "Open directory must follow Open current directory in Explorer.");

            // A browsed path follows the same smart/current/new-tab preference as history.
            var tabs = (IList)typeof(MainWindow).GetField("_tabs", flags)!.GetValue(window)!;
            var profile = Enum.Parse(typeof(MainWindow).GetNestedType("TerminalProfile", BindingFlags.NonPublic)!, "CommandPrompt");
            object ActivePane() => Get(tabs[tabs.Count - 1]!, "ActivePane")!;
            string? directoryError = null;
            Action<string> reportError = message => directoryError = message;
            typeof(MainWindow).GetField("_receivingDetachedTab", flags)!.SetValue(window, true);
            Call(window, "CreateTerminalTab", profile, current, null); window.Show();
            var untouched = ActivePane();
            TrackProcess(untouched);
            Call(window, "OpenDirectoryAtCore", profile, destination, null, DirectoryOpenMode.Smart, reportError);
            Check(directoryError is null, "Smart mode must not report an error for an existing directory.");
            Check(tabs.Count == 1 && !ReferenceEquals(untouched, ActivePane()), "Smart mode must reuse an untouched tab.");
            Check((string?)Get(ActivePane(), "CurrentDirectory") == destination, "The picked folder must start the session.");
            TrackProcess(ActivePane());
            Call(window, "OpenDirectoryAtCore", profile, destination, null, DirectoryOpenMode.AlwaysNewTab, reportError);
            Check(directoryError is null, "New-tab mode must not report an error for an existing directory.");
            Check(tabs.Count == 2, "Always new must open a separate tab for a picked folder.");
            TrackProcess(ActivePane());
            // Capture the error through the same production operation without
            // opening a native modal MessageBox that waits forever on CI.
            var beforeUnavailable = ActivePane();
            Call(window, "OpenDirectoryAtCore", profile, Path.Combine(root, "missing"), null,
                DirectoryOpenMode.AlwaysNewTab, reportError);
            Check(directoryError == "This directory is currently unavailable.",
                "An unavailable directory must report the expected error.");
            Check(tabs.Count == 2, "An unavailable picked folder must not open a tab.");
            Check(ReferenceEquals(beforeUnavailable, ActivePane()),
                "An unavailable directory must preserve the active terminal pane.");
            // The picked folder inherits the shell of the pane in view.
            var visiblePane = ActivePane();
            var shell = Call(window, "BrowseShell", visiblePane)!;
            Check(shell.GetType().GetField("Item1")!.GetValue(shell)!.ToString() == "CommandPrompt",
                "Browse must use the visible pane's shell.");
            var wslPane = Call(window, "CreatePane", Enum.Parse(typeof(MainWindow).GetNestedType("TerminalProfile", BindingFlags.NonPublic)!, "Wsl"))!;
            typeof(MainWindow).GetNestedType("TerminalPane", BindingFlags.NonPublic)!.GetProperty("WslDistribution")!.SetValue(wslPane, "Ubuntu");
            var wslShell = Call(window, "BrowseShell", wslPane)!;
            Check(wslShell.GetType().GetField("Item2")!.GetValue(wslShell)?.ToString() == "Ubuntu",
                "Browse must keep the WSL distribution of the visible pane.");
        }
        finally
        {
            // These are exclusively the CMD fixtures created above. End and
            // await them explicitly: closing a pseudoconsole does not promise
            // that its client has released its working-directory handle yet.
            // Do not enumerate or terminate any unrelated user processes.
            foreach (var process in ownedProcesses)
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                }
                finally { process.Dispose(); }
            }
            window.Hide(); window.Close();
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registry, false);
            // Window close disposes ConPTY sessions asynchronously. CMD may
            // briefly retain its working-directory handle after the window is
            // gone, especially on slower hosted runners. Do not race cleanup
            // against native process teardown or hide a persistent failure.
            var cleanupRoot = Path.GetFullPath(root);
            Check(string.Equals(Path.GetDirectoryName(cleanupRoot), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(cleanupRoot).StartsWith("rtl-browse-", StringComparison.Ordinal), "Cleanup must stay inside this test's temporary directory.");
            Task.Run(async () =>
            {
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (true)
                {
                    try { Directory.Delete(cleanupRoot, recursive: true); return; }
                    catch (IOException) when (DateTime.UtcNow < deadline) { await Task.Delay(50).ConfigureAwait(false); }
                }
            }).GetAwaiter().GetResult();
        }

        var history = new DirectoryHistoryWindow(new DirectoryHistoryStore(registry));
        try
        {
            Check(history.FindName("BrowseButton") is Button { IsEnabled: true }, "Directory history must offer a browse action.");
        }
        finally { history.Close(); }

        UiText.Select(UiLanguage.Persian, persist: false);
        Check(UiText.Get("Browse...") != "Browse..." && UiText.Get("Open _directory...") != "Open _directory...",
            "Browse actions must be translated.");
        UiText.Select(UiLanguage.English, persist: false);
        Console.WriteLine("PASS browse entry points, selection normalization, smart/new-tab reuse and translated labels");
    }
    private static void CheckDelayedOutputReader()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        var profile = Enum.Parse(typeof(MainWindow).GetNestedType("TerminalProfile", BindingFlags.NonPublic)!, "CommandPrompt");
        var pane = typeof(MainWindow).GetMethod("CreatePane", flags)!.Invoke(window, [profile])!;
        var session = new ConPtySession(100, 30);
        var cancellation = new CancellationTokenSource();
        try
        {
            session.Start(ShellPath.WindowsArgument(Path.Combine(Environment.SystemDirectory, "cmd.exe")) +
                " /d /c \"for /l %i in (1,1,2000) do @echo output-drain-fixture\"", Path.GetTempPath());
            pane.GetType().GetProperty("Session")!.SetValue(pane, session);
            pane.GetType().GetProperty("Buffer")!.SetValue(pane, new TerminalBuffer(100, 30));
            pane.GetType().GetProperty("CancellationTokenSource")!.SetValue(pane, cancellation);
            var read = (Action)typeof(MainWindow).GetMethod("CaptureOutputLoop", flags)!.Invoke(window, [pane])!;
            // Deliberately clear the pane/session before the reader is scheduled.
            var closing = (Task)pane.GetType().GetMethod("DisposeAsync")!.Invoke(pane, null)!;
            if (pane.GetType().GetProperty("Session")!.GetValue(pane) is not null)
                throw new Exception("Delayed reader fixture did not clear its pane session.");
            Task.WhenAll(closing, Task.Run(read)).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Console.WriteLine("PASS delayed output reader drains its captured ConPTY session after pane disposal starts");
        }
        finally { session.Dispose(); cancellation.Dispose(); window.Close(); }
    }

}
