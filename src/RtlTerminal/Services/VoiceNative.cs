using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace RtlTerminal;

internal static class VoiceNative
{
    private static readonly Dictionary<string, nint> PinnedLibraries = new(StringComparer.OrdinalIgnoreCase);
    internal static bool IsSupported => RuntimeInformation.ProcessArchitecture == Architecture.X64;
    internal static int Threads => Math.Clamp(Environment.ProcessorCount, 4, 8);

    internal static float[] Pad(short[] pcm, int tail)
    {
        const int lead = 1600;
        var audio = new float[lead + pcm.Length + tail];
        for (int i = 0; i < pcm.Length; i++) audio[lead + i] = pcm[i] / 32768f;
        return audio;
    }

    private static nint Load(string path)
    {
        // Look next to the verified runtime first, then in Windows system directories.
        var library = LoadLibraryEx(path, 0, 0x00000100 | 0x00000800);
        if (library == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        return library;
    }

    internal static nint LoadPinned(string path)
    {
        path = Path.GetFullPath(path);
        // CPU runtimes can retain worker threads after a model is freed. Keep the
        // runtime code loaded while releasing its much larger model and session state.
        lock (PinnedLibraries)
        {
            if (!PinnedLibraries.TryGetValue(path, out var library))
                PinnedLibraries[path] = library = Load(path);
            return library;
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibraryEx(string file, nint reserved, uint flags);
}
