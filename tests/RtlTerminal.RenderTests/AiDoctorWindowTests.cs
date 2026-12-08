using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using RtlTerminal;
using RtlTerminal.AI;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    private static void CheckDoctorWindowMovement()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply(AppThemeKind.Dark); UiText.Select(UiLanguage.English, false);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow { Left = -20000, Top = -20000, Width = 1000, Height = 700, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
        typeof(MainWindow).GetField("_receivingDetachedTab", flags)!.SetValue(window, true);
        try
        {
            typeof(MainWindow).GetMethod("OpenDoctorCore", flags)!.Invoke(window, null);
            var host = (ContentControl)window.FindName("InternalTabContent");
            var view = (DoctorView)host.Content;
            typeof(DoctorView).GetField("loadedOnce", flags)!.SetValue(view, 1);
            typeof(DoctorView).GetField("snapshot", flags)!.SetValue(view, new DiagnosticReportSnapshot("Windows", DiagnosticScanMode.Quick, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false,
                [new("path.warn", "path-environment", DiagnosticCategory.PathEnvironment, "Windows", DiagnosticStatus.Warning, "Long path", "Resize fixture", Details: @"C:\" + new string('w', 4000), CheckedAt: DateTimeOffset.UtcNow)]));
            view.RenderResults(); window.Show();
            var handle = new WindowInteropHelper(window).Handle;
            foreach (var mode in new[] { (false, false), (true, false), (true, true) })
            {
            typeof(MainWindow).GetMethod("ApplyAutoHideMenu", flags)!.Invoke(window, [mode.Item1, mode.Item2]);
            foreach (var width in new[] { 1000, 520, 800, 480, 1200, 600 })
            {
                SendMessage(handle, 0x0231, IntPtr.Zero, IntPtr.Zero);
                if (!SetWindowPos(handle, IntPtr.Zero, -20000 + width, -20000 + width / 2, width, 700, 0x0014))
                    throw new Exception("Native move/resize failed.");
                SendMessage(handle, 0x0232, IntPtr.Zero, IntPtr.Zero);
                window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
                window.UpdateLayout();
                typeof(MainWindow).GetMethod("UpdatePaneSizing", flags)!.Invoke(window, null);
                if (window.MinWidth > 480.5)
                    throw new Exception($"Moving Doctor changed the window minimum width to {window.MinWidth}; hidden terminal dimensions must not drive internal pages.");
                var root = (FrameworkElement)window.Content;
                var close = (FrameworkElement)window.FindName(mode.Item1 && mode.Item2 ? "CompactCloseButton" : "CloseWindowButton");
                var edge = close.TranslatePoint(new Point(close.ActualWidth, close.ActualHeight), root);
                if (close.ActualWidth < 1 || edge.X > root.ActualWidth + 1 || view.ActualWidth > root.ActualWidth + 1 || view.ActualHeight < 100)
                    throw new Exception("Doctor native movement must preserve visible caption and viewport bounds.");
                if (!Descendants(window).OfType<TextBlock>().Any(t => t.Text == "AI Setup Doctor"))
                    throw new Exception("Doctor title must remain in the visual tree after native movement.");
            }
            }
            Console.WriteLine("PASS normal/menu-hide/full-hide native offscreen Doctor move/resize with long expanded paths preserves caption and viewport");
        }
        finally { window.Close(); }
    }
}
