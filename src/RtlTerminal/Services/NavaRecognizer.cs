using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RtlTerminal;

internal sealed unsafe class NavaRecognizer : IDisposable
{
    private readonly nint _runtime, _context;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _free;
    private readonly delegate* unmanaged[Cdecl]<nint, FullParameters, float*, int, int> _full;
    private readonly delegate* unmanaged[Cdecl]<int, FullParameters*> _defaults;
    private readonly delegate* unmanaged[Cdecl]<FullParameters*, void> _freeParameters;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _segments;
    private readonly delegate* unmanaged[Cdecl]<nint, int, nint> _segmentText;

    internal NavaRecognizer(string modelPath, string runtime)
    {
        _runtime = VoiceNative.LoadPinned(Path.Combine(runtime, "whisper.dll"));
        try
        {
            var version = (delegate* unmanaged[Cdecl]<nint>)Export("whisper_version");
            if (Marshal.PtrToStringUTF8(version()) is not ("1.8.3" or "1.9.6-dev"))
                throw new NotSupportedException("This whisper.cpp runtime is unsupported by Nava.");
            _free = (delegate* unmanaged[Cdecl]<nint, void>)Export("whisper_free");
            _full = (delegate* unmanaged[Cdecl]<nint, FullParameters, float*, int, int>)Export("whisper_full");
            _defaults = (delegate* unmanaged[Cdecl]<int, FullParameters*>)Export("whisper_full_default_params_by_ref");
            _freeParameters = (delegate* unmanaged[Cdecl]<FullParameters*, void>)Export("whisper_free_params");
            _segments = (delegate* unmanaged[Cdecl]<nint, int>)Export("whisper_full_n_segments");
            _segmentText = (delegate* unmanaged[Cdecl]<nint, int, nint>)Export("whisper_full_get_segment_text");
            var defaults = (delegate* unmanaged[Cdecl]<ContextParameters*>)Export("whisper_context_default_params_by_ref");
            var freeDefaults = (delegate* unmanaged[Cdecl]<ContextParameters*, void>)Export("whisper_free_context_params");
            var init = (delegate* unmanaged[Cdecl]<byte*, ContextParameters, nint>)Export("whisper_init_from_file_with_params");
            var path = Encoding.UTF8.GetBytes(modelPath + "\0");
            var settings = defaults();
            try
            {
                settings->UseGpu = 0;
                settings->FlashAttention = 0;
                fixed (byte* filename = path) _context = init(filename, *settings);
            }
            finally { freeDefaults(settings); }
            if (_context == 0) throw new InvalidDataException("Nava could not load its model.");
        }
        catch { Dispose(); throw; }

        nint Export(string name) => NativeLibrary.GetExport(_runtime, name);
    }

    internal string Transcribe(short[] pcm)
    {
        var audio = VoiceNative.Pad(pcm, 8000);
        var defaults = _defaults(0); // Greedy sampling.
        var settings = *defaults;
        _freeParameters(defaults);
        settings.Threads = VoiceNative.Threads;
        settings.BestOf = 1;
        settings.TemperatureIncrement = 0;
        settings.AudioContext = Math.Clamp((int)Math.Ceiling((audio.Length / 16000.0 + 2) * 50), 384, 1500);
        settings.NoContext = settings.NoTimestamps = settings.SuppressBlank = settings.SuppressNonSpeech = 1;
        settings.Translate = settings.SingleSegment = settings.PrintSpecial = settings.PrintProgress =
            settings.PrintRealtime = settings.PrintTimestamps = 0;
        fixed (float* data = audio)
        fixed (byte* language = "fa\0"u8)
        {
            settings.Language = (nint)language;
            if (_full(_context, settings, data, audio.Length) != 0)
                throw new InvalidOperationException("Nava could not transcribe this recording.");
        }
        var text = new StringBuilder();
        for (int i = 0, count = _segments(_context); i < count; i++)
        {
            if (Marshal.PtrToStringUTF8(_segmentText(_context, i)) is not { Length: > 0 } segment) continue;
            if (text.Length > 0 && text[^1] != ' ' && segment[0] != ' ') text.Append(' ');
            text.Append(segment);
        }
        return text.ToString().Trim();
    }

    public void Dispose()
    {
        if (_context != 0) _free(_context);
    }

    // Shared Windows x64 layouts of the pinned whisper.cpp 1.8.3 and Shenava 1.9.6 builds.
    // Start with the upstream default structs to preserve all fields we do not override.
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct ContextParameters
    {
        [FieldOffset(0)] public byte UseGpu;
        [FieldOffset(1)] public byte FlashAttention;
    }

    [StructLayout(LayoutKind.Explicit, Size = 304)]
    private struct FullParameters
    {
        [FieldOffset(4)] public int Threads;
        [FieldOffset(20)] public byte Translate;
        [FieldOffset(21)] public byte NoContext;
        [FieldOffset(22)] public byte NoTimestamps;
        [FieldOffset(23)] public byte SingleSegment;
        [FieldOffset(24)] public byte PrintSpecial;
        [FieldOffset(25)] public byte PrintProgress;
        [FieldOffset(26)] public byte PrintRealtime;
        [FieldOffset(27)] public byte PrintTimestamps;
        [FieldOffset(56)] public int AudioContext;
        [FieldOffset(104)] public nint Language;
        [FieldOffset(113)] public byte SuppressBlank;
        [FieldOffset(114)] public byte SuppressNonSpeech;
        [FieldOffset(128)] public float TemperatureIncrement;
        [FieldOffset(144)] public int BestOf;
    }
}
