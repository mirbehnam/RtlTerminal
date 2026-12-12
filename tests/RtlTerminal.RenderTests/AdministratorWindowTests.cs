using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
            UiText.Select(UiLanguage.English, persist: false);
            foreach (var theme in new[] { AppThemeKind.Dark, AppThemeKind.Light })
            {
                AppTheme.Apply(theme);
                // Render the actual File item through the production submenu template.
                // Checking Icon alone would miss a template that never presents it.
                item.Style = (Style)window.FindResource("DarkSubmenuItemStyle");
                item.ApplyTemplate();
                item.Measure(new Size(300, 40));
                item.Arrange(new Rect(0, 0, 300, item.DesiredSize.Height));
                item.UpdateLayout();
                var icon = item.Icon as FrameworkElement;
                if (icon is null || VisualTreeHelper.GetParent(icon) is null ||
                    icon.ActualWidth <= 0 || icon.ActualHeight <= 0)
                    throw new Exception("Administrator shield exists in Icon but is absent from the rendered File menu.");
                RenderTargetBitmap Capture()
                {
                    var bitmap = new RenderTargetBitmap(300, (int)Math.Ceiling(item.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    var backdrop = new DrawingVisual();
                    using (var drawing = backdrop.RenderOpen())
                        drawing.DrawRectangle((Brush)window.FindResource("MenuBackgroundBrush"), null,
                            new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
                    bitmap.Render(backdrop);
                    bitmap.Render(item);
                    return bitmap;
                }
                var shown = Capture();
                icon.Visibility = Visibility.Hidden;
                item.UpdateLayout();
                var hidden = Capture();
                icon.Visibility = Visibility.Visible;
                var pixels = new byte[shown.PixelWidth * shown.PixelHeight * 4];
                var without = new byte[pixels.Length];
                shown.CopyPixels(pixels, shown.PixelWidth * 4, 0);
                hidden.CopyPixels(without, hidden.PixelWidth * 4, 0);
                if (pixels.Zip(without).Count(pair => pair.First != pair.Second) < 20)
                    throw new Exception("Administrator shield does not contribute visible pixels to the menu.");
                Directory.CreateDirectory("artifacts/render-checks");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(shown));
                using var output = File.Create($"artifacts/render-checks/administrator-menu-{theme}.png");
                encoder.Save(output);
                var check = (TextBlock)item.Template.FindName("CheckMark", item);
                var presenter = (ContentPresenter)item.Template.FindName("IconPresenter", item);
                item.IsChecked = true;
                item.UpdateLayout();
                if (check.Visibility != Visibility.Visible || presenter.Visibility != Visibility.Collapsed)
                    throw new Exception("A checked menu item must show its checkmark without overlapping its icon.");
                item.IsChecked = false;
            }
        }
        finally { window.Close(); UiText.Select(language, persist: false); }
        Console.WriteLine("PASS administrator File action, localization, apphost/DLL plans, no inherited flags, UAC cancellation and launch failure");
        Console.WriteLine("PASS administrator menu shield renders visible pixels in light/dark templates and preserves checkmarks");
    }
}
