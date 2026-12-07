using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RtlTerminal;

internal sealed unsafe class PhononRecognizer : IDisposable
{
    private const int Blank = 8192;
    private const int Channels = 640;
    private readonly nint* _api;
    private readonly string[] _vocabulary = new string[Blank];
    private nint _environment, _encoder, _decoder, _memory;

    internal PhononRecognizer(string root, string runtime)
    {
        var library = VoiceNative.LoadPinned(Path.Combine(runtime, "onnxruntime.dll"));
        try
        {
            var getBase = (delegate* unmanaged<nint*>)NativeLibrary.GetExport(library, "OrtGetApiBase");
            _api = ((delegate* unmanaged<uint, nint*>)getBase()[0])(17);
            if (_api == null) throw new NotSupportedException("ONNX Runtime API 17 is unavailable.");
            nint environment, memory;
            fixed (byte* id = "RtlTerminal\0"u8)
                Check(((delegate* unmanaged<int, byte*, nint*, nint>)_api[3])(3, id, &environment));
            _environment = environment;
            _encoder = CreateSession(Path.Combine(root, "encoder.exact2x2.onnx"), VoiceNative.Threads);
            _decoder = CreateSession(Path.Combine(root, "decoder_joint.int8.onnx"), 1);
            Check(((delegate* unmanaged<int, int, nint*, nint>)_api[69])(1, 0, &memory));
            _memory = memory;
            foreach (var line in File.ReadLines(Path.Combine(root, "vocab.txt")))
            {
                var separator = line.LastIndexOf(' ');
                if (separator >= 0 && int.TryParse(line.AsSpan(separator + 1), out int id) && (uint)id < Blank)
                    _vocabulary[id] = line[..separator];
            }
        }
        catch { Dispose(); throw; }
    }

    // Slots come from the published OrtApi v17 C table. The API orders existing slots
    // identically in later releases, and GetApi(17) rejects incompatible runtimes.
    private nint CreateSession(string path, int threads)
    {
        nint options;
        Check(((delegate* unmanaged<nint*, nint>)_api[10])(&options));
        try
        {
            Set(options, 13, 0);   // Sequential execution.
            Set(options, 23, 99);  // All graph optimizations.
            Set(options, 24, threads);
            Set(options, 25, 1);
            nint session;
            fixed (char* nativePath = path)
                Check(((delegate* unmanaged<nint, char*, nint, nint*, nint>)_api[7])(
                    _environment, nativePath, options, &session));
            return session;
        }
        finally { Release(100, options); }

        void Set(nint target, int slot, int value) => Check(((delegate* unmanaged<nint, int, nint>)_api[slot])(target, value));
    }

    internal string Transcribe(short[] pcm)
    {
        var audio = VoiceNative.Pad(pcm, 4800);
        var features = PhononFeatures.Compute(audio);
        nint encoded = 0;
        fixed (float* data = features)
        fixed (byte* inputName = "features\0"u8, outputName = "encoded\0"u8)
        {
            long* shape = stackalloc long[] { 1, audio.Length / PhononFeatures.Hop, PhononFeatures.Bands };
            byte** inputNames = stackalloc byte*[] { inputName };
            byte** outputNames = stackalloc byte*[] { outputName };
            nint input = Tensor(data, features.Length, shape, 3);
            try { Run(_encoder, inputNames, &input, 1, outputNames, 1, &encoded); }
            finally { Release(96, input); }
        }
        try
        {
            nint info;
            nuint count;
            Check(((delegate* unmanaged<nint, nint*, nint>)_api[65])(encoded, &info));
            try { Check(((delegate* unmanaged<nint, nuint*, nint>)_api[64])(info, &count)); }
            finally { Release(99, info); }
            if (count % Channels != 0) throw new InvalidDataException("Unexpected Phonon encoder output.");
            return Decode(Data(encoded), checked((int)(count / Channels)));
        }
        finally { Release(96, encoded); }
    }

    private string Decode(float* encoded, int frames)
    {
        const int stateSize = Channels * 2;
        float* h = stackalloc float[stateSize];
        float* c = stackalloc float[stateSize];
        new Span<float>(h, stateSize).Clear();
        new Span<float>(c, stateSize).Clear();
        int token = Blank, step = 0, emitted = 0;
        long* stateShape = stackalloc long[] { 2, 1, Channels };
        long* frameShape = stackalloc long[] { 1, Channels };
        long tokenShape = 1;
        nint* inputs = stackalloc nint[4];
        nint* outputs = stackalloc nint[3];
        var text = new StringBuilder();
        fixed (byte* encodedName = "encoded\0"u8, tokenName = "token\0"u8, hName = "h\0"u8, cName = "c\0"u8,
            logitsName = "logits\0"u8, nextHName = "h_out\0"u8, nextCName = "c_out\0"u8)
        {
            byte** inputNames = stackalloc byte*[] { encodedName, tokenName, hName, cName };
            byte** outputNames = stackalloc byte*[] { logitsName, nextHName, nextCName };
            while (step < frames)
            {
                new Span<nint>(inputs, 4).Clear();
                new Span<nint>(outputs, 3).Clear();
                try
                {
                    inputs[0] = Tensor(encoded + step * Channels, Channels, frameShape, 2);
                    inputs[1] = Tensor(&token, 1, &tokenShape, 1, elementType: 6);
                    inputs[2] = Tensor(h, stateSize, stateShape, 3);
                    inputs[3] = Tensor(c, stateSize, stateShape, 3);
                    Run(_decoder, inputNames, inputs, 4, outputNames, 3, outputs);
                    float* logits = Data(outputs[0]);
                    int next = ArgMax(logits, Blank + 1);
                    int duration = ArgMax(logits + Blank + 1, 5);
                    if (next != Blank)
                    {
                        token = next;
                        if (_vocabulary[token] is { Length: > 0 } piece && !(piece[0] == '<' && piece[^1] == '>'))
                            text.Append(piece.Replace('▁', ' '));
                        new ReadOnlySpan<float>(Data(outputs[1]), stateSize).CopyTo(new Span<float>(h, stateSize));
                        new ReadOnlySpan<float>(Data(outputs[2]), stateSize).CopyTo(new Span<float>(c, stateSize));
                        emitted++;
                    }
                    if (duration == 0 && (next == Blank || emitted >= 10)) duration = 1;
                    if (duration > 0) emitted = 0;
                    step += duration;
                }
                finally
                {
                    foreach (var output in new Span<nint>(outputs, 3)) Release(96, output);
                    foreach (var input in new Span<nint>(inputs, 4)) Release(96, input);
                }
            }
        }
        return text.ToString().Trim();
    }

    private static int ArgMax(float* scores, int count)
    {
        int best = 0;
        for (int i = 1; i < count; i++)
            if (scores[i] > scores[best]) best = i;
        return best;
    }

    private nint Tensor(void* data, int count, long* shape, nuint dimensions, int elementType = 1)
    {
        nint value;
        Check(((delegate* unmanaged<nint, void*, nuint, long*, nuint, int, nint*, nint>)_api[49])(
            _memory, data, (nuint)count * sizeof(float), shape, dimensions, elementType, &value));
        return value;
    }

    private void Run(nint session, byte** names, nint* inputs, nuint count, byte** outputs, nuint outputCount, nint* result) =>
        Check(((delegate* unmanaged<nint, nint, byte**, nint*, nuint, byte**, nuint, nint*, nint>)_api[9])(
            session, 0, names, inputs, count, outputs, outputCount, result));

    private float* Data(nint value)
    {
        void* data;
        Check(((delegate* unmanaged<nint, void**, nint>)_api[51])(value, &data));
        return (float*)data;
    }

    private void Check(nint status)
    {
        if (status == 0) return;
        var message = Marshal.PtrToStringUTF8(((delegate* unmanaged<nint, nint>)_api[2])(status));
        Release(93, status);
        throw new InvalidOperationException(message ?? "ONNX speech recognition failed.");
    }

    private void Release(int slot, nint value)
    {
        if (value != 0) ((delegate* unmanaged<nint, void>)_api[slot])(value);
    }

    public void Dispose()
    {
        Release(94, _memory);
        Release(95, _decoder);
        Release(95, _encoder);
        Release(92, _environment);
    }
}
