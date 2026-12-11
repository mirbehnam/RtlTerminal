using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RtlTerminal;

/// <summary>Suppress native loader dialogs in diagnostic children, restoring the parent immediately.</summary>
internal static class ProbeProcessLaunch
{
    private static readonly object gate = new();
    [DllImport("kernel32.dll")] internal static extern uint GetErrorMode();
    [DllImport("kernel32.dll")] private static extern uint SetErrorMode(uint mode);
    internal static void Start(Process process)
    {
        // The child's process error mode is inherited. Thread error mode alone
        // does not supply this process-creation contract. Never hold across await.
        lock (gate)
        {
            var previous = GetErrorMode();
            SetErrorMode(previous | 0x0001u | 0x0002u | 0x8000u);
            try { process.Start(); }
            finally { SetErrorMode(previous); }
        }
    }
}
