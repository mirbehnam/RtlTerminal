using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RtlTerminal;

internal static class EnvironmentChangeNotification
{
    internal static void Notify()
    {
        var windows = new List<IntPtr>();
        EnumWindows((window, _) => { windows.Add(window); return windows.Count < 4096; }, IntPtr.Zero);
        var watch = Stopwatch.StartNew();
        Notify(windows, () => watch.ElapsedMilliseconds, (window, timeout) =>
            SendMessageTimeout(window, 0x001A, IntPtr.Zero, "Environment", 2 | 32, timeout, out _));
    }

    // HWND_BROADCAST applies its timeout per recipient, not to the whole broadcast.
    // Share one total budget so unrelated hung windows cannot stall PATH repair.
    internal static void Notify(IEnumerable<IntPtr> windows, Func<long> elapsedMilliseconds, Action<IntPtr, uint> send)
    {
        foreach (var window in windows)
        {
            var remaining = 1000 - elapsedMilliseconds();
            if (remaining <= 0) break;
            send(window, (uint)Math.Min(50, remaining));
        }
    }
    private delegate bool EnumWindowCallback(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam,
        uint flags, uint timeout, out IntPtr result);
}
