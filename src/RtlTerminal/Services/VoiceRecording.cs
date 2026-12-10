using System.Runtime.InteropServices;

namespace RtlTerminal;

internal sealed unsafe class VoiceRecording : IDisposable
{
    internal const int SampleRate = 16000;
    internal const int MaxSeconds = 90;
    private const int BufferCount = 8;
    private const int BufferSamples = SampleRate / 10;
    private const uint BufferDone = 1;
    private readonly short[] _samples = new short[SampleRate * MaxSeconds];
    private readonly short[] _input = GC.AllocateUninitializedArray<short>(BufferCount * BufferSamples, pinned: true);
    private nint _device;
    private Header* _headers;
    private int _prepared, _next, _written;
    private readonly VoiceSegments _segments;
    internal double InputLevel { get; private set; }
    internal int SampleCount => _written;
    internal bool HasInputSignal => VoiceSegments.HasInputSignal(_samples.AsSpan(0, _written));
    internal IEnumerable<short[]> TakeSegments(bool final = false) => _segments.Take(_samples, _written, final);
    internal short[] Copy(int from, int count) => _samples.AsSpan(from, count).ToArray();

    internal VoiceRecording()
    {
        _segments = new VoiceSegments(AppSettings.LoadVoiceCapture());
        var format = new WaveFormat
        {
            Tag = 1, Channels = 1, SamplesPerSecond = SampleRate, BytesPerSecond = SampleRate * sizeof(short),
            BlockAlign = sizeof(short), BitsPerSample = 16
        };
        try
        {
            Check(waveInOpen(out _device, uint.MaxValue, ref format, 0, 0, 0));
            _headers = (Header*)NativeMemory.AllocZeroed(BufferCount, (nuint)sizeof(Header));
            fixed (short* data = _input)
                for (int i = 0; i < BufferCount; i++)
                {
                    var header = _headers + i;
                    header->Data = data + i * BufferSamples;
                    header->BufferLength = BufferSamples * sizeof(short);
                    Check(waveInPrepareHeader(_device, header, (uint)sizeof(Header)));
                    _prepared++;
                    Check(waveInAddBuffer(_device, header, (uint)sizeof(Header)));
                }
            Check(waveInStart(_device));
        }
        catch { Dispose(); throw; }
    }

    internal bool Poll()
    {
        Drain(requeue: true);
        return _written == _samples.Length;
    }

    internal void Stop()
    {
        // waveInStop returns the current partial buffer with its recorded byte count.
        Check(waveInStop(_device));
        Drain(requeue: false);
        Check(waveInReset(_device));
        Drain(requeue: false);
    }

    private void Drain(bool requeue)
    {
        double peak = 0;
        for (int i = 0; i < BufferCount && _written < _samples.Length; i++)
        {
            var header = _headers + _next;
            if ((Volatile.Read(ref header->Flags) & BufferDone) == 0) break;
            int count = Math.Min(Math.Min((int)(header->BytesRecorded / sizeof(short)), BufferSamples), _samples.Length - _written);
            var captured = new ReadOnlySpan<short>(header->Data, count);
            captured.CopyTo(_samples.AsSpan(_written));
            foreach (var sample in captured) peak = Math.Max(peak, Math.Abs(sample / 32768.0));
            _written += count;
            header->BytesRecorded = 0;
            if (requeue && _written < _samples.Length)
                Check(waveInAddBuffer(_device, header, (uint)sizeof(Header)));
            _next = (_next + 1) % BufferCount;
        }
        InputLevel = Math.Max(peak, InputLevel * .7);
    }

    public void Dispose()
    {
        if (_device == 0) return;
        _ = waveInReset(_device);
        for (int i = 0; i < _prepared; i++)
            _ = waveInUnprepareHeader(_device, _headers + i, (uint)sizeof(Header));
        _ = waveInClose(_device);
        _device = 0;
        NativeMemory.Free(_headers);
        _headers = null;
    }

    private static void Check(uint result)
    {
        if (result != 0)
            throw new InvalidOperationException($"Windows microphone error ({result}). Check the default input device and microphone access.");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public short* Data;
        public uint BufferLength, BytesRecorded;
        public nuint User;
        public uint Flags, Loops;
        public nint Next;
        public nuint Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveInOpen(out nint device, uint deviceId, ref WaveFormat format, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(nint device);
    [DllImport("winmm.dll")] private static extern uint waveInStop(nint device);
    [DllImport("winmm.dll")] private static extern uint waveInReset(nint device);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(nint device, Header* header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInClose(nint device);
}
