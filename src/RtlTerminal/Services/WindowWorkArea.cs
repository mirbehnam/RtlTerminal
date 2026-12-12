using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RtlTerminal;

internal static class WindowWorkArea
{
    // SizeToContent dialogs can grow after asynchronous content arrives. Keep the
    // complete window inside its monitor, using physical coordinates across DPI changes.
    public static void AttachDialog(Window window, double preferredWidth, double maximumHeight)
    {
        var placing = false;
        var loaded = false;
        void Fit(bool center)
        {
            if (placing || !window.IsLoaded) return;
            placing = true;
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                var target = center && window.Owner is { IsVisible: true } owner ? owner : window;
                var targetHandle = new WindowInteropHelper(target).Handle;
                var monitor = MonitorFromWindow(targetHandle, 2);
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(monitor, ref info) || !GetWindowRect(handle, out var current)) return;
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
                var work = new Rect(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
                window.MaxWidth = Math.Min(preferredWidth, Math.Max(1, work.Width / dpi.DpiScaleX - 24));
                window.MaxHeight = Math.Min(maximumHeight, Math.Max(1, work.Height / dpi.DpiScaleY - 24));
                window.UpdateLayout();
                GetWindowRect(handle, out current);
                var bounds = new Rect(current.Left, current.Top, current.Right - current.Left, current.Bottom - current.Top);
                if (center && GetWindowRect(targetHandle, out var parent))
                    bounds.Location = new Point(parent.Left + (parent.Right - parent.Left - bounds.Width) / 2,
                        parent.Top + (parent.Bottom - parent.Top - bounds.Height) / 2);
                var fitted = FitDialogBounds(bounds, work);
                if (Math.Abs(current.Left - fitted.Left) >= 1 || Math.Abs(current.Top - fitted.Top) >= 1)
                    SetWindowPos(handle, IntPtr.Zero, (int)fitted.Left, (int)fitted.Top, 0, 0, 0x15); // move only, no activation
            }
            finally { placing = false; }
        }
        window.Loaded += (_, _) => { loaded = true; Fit(true); };
        window.SizeChanged += (_, _) => { if (loaded) Fit(false); };
        window.LocationChanged += (_, _) => { if (loaded) Fit(false); };
        window.DpiChanged += (_, _) => { if (loaded) Fit(false); };
    }

    internal static Rect FitDialogBounds(Rect bounds, Rect work) => new(
        Math.Clamp(bounds.Left, work.Left, Math.Max(work.Left, work.Right - bounds.Width)),
        Math.Clamp(bounds.Top, work.Top, Math.Max(work.Top, work.Bottom - bounds.Height)),
        Math.Min(bounds.Width, work.Width), Math.Min(bounds.Height, work.Height));

    public static void PlaceDialog(Window window, FrameworkElement target)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(new WindowInteropHelper(Window.GetWindow(target)).Handle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(target);
        var point = target.PointToScreen(new Point(0, 0));
        var width = Math.Min(window.Width * dpi.DpiScaleX, info.Work.Right - info.Work.Left);
        var height = Math.Min(window.Height * dpi.DpiScaleY, info.Work.Bottom - info.Work.Top);
        window.MinWidth = Math.Min(window.MinWidth, width / dpi.DpiScaleX); window.MinHeight = Math.Min(window.MinHeight, height / dpi.DpiScaleY);
        var x = Math.Clamp(point.X + (target.ActualWidth * dpi.DpiScaleX - width) / 2, info.Work.Left, info.Work.Right - width);
        var y = Math.Clamp(point.Y + (target.ActualHeight * dpi.DpiScaleY - height) / 2, info.Work.Top, info.Work.Bottom - height);
        SetWindowPos(handle, IntPtr.Zero, (int)x, (int)y, (int)width, (int)height, 0x14);
    }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RectI bounds);
    public static void Attach(Window window, Func<bool>? isFullScreen = null)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        HwndSourceHook hook = (IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            HandleMessage(hwnd, message, wParam, lParam, ref handled, isFullScreen?.Invoke() == true);
        source?.AddHook(hook);
        window.Closed += (_, _) => source?.RemoveHook(hook);
    }

    public static double GetAvailableWidth(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var monitor = handle == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(handle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return SystemParameters.WorkArea.Width;
        var area = window is MainWindow { IsFullScreen: true } ? info.Monitor : info.Work;
        return (area.Right - area.Left) / System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
    }

    private static IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled, bool fullScreen)
    {
        if (message != 0x0024) return IntPtr.Zero; // WM_GETMINMAXINFO
        var monitor = MonitorFromWindow(hwnd, 2); // nearest monitor, including secondary displays
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;
        var bounds = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var area = fullScreen ? info.Monitor : info.Work;
        bounds.MaxPosition = new PointI { X = area.Left - info.Monitor.Left, Y = area.Top - info.Monitor.Top };
        bounds.MaxSize = new PointI { X = area.Right - area.Left, Y = area.Bottom - area.Top };
        Marshal.StructureToPtr(bounds, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct PointI { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public RectI Monitor, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct MinMaxInfo
    { public PointI Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
