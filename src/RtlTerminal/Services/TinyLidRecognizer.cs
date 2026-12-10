using System.IO;
using System.Runtime.InteropServices;

namespace RtlTerminal;

internal sealed record TinyLidVerdict(string Language, float Probability, bool Sure);

// Spoken language identification (tinylid): the language is picked from the audio
// itself, with Telegram-style confidence steps, instead of trusting the ASR
// decoder's own guess between scripts.
internal sealed unsafe class TinyLidRecognizer : IDisposable
{
    internal static readonly int[] Steps = [1000, 2000, 5000, 10000, 20000];
    internal const float SwitchConfirmed = 0.8f;
    private const int SampleRate = 16000;
    private const int MaxSpeechSamples = SampleRate * 30;
    private readonly nint _model;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _free;
    private readonly delegate* unmanaged[Cdecl]<nint, float*, nuint, uint, int, float*, int> _predict;
    private readonly delegate* unmanaged[Cdecl]<nint, float*, byte*, float*, int> _restrict;

    internal string[] Languages { get; }

    internal TinyLidRecognizer(string modelGzipPath, string runtime)
    {
        var library = VoiceNative.LoadPinned(Path.Combine(runtime, "tinylid.dll"));
        var load = (delegate* unmanaged[Cdecl]<byte*, nuint, nint>)Export("tinylid_load");
        _free = (delegate* unmanaged[Cdecl]<nint, void>)Export("tinylid_free");
        _predict = (delegate* unmanaged[Cdecl]<nint, float*, nuint, uint, int, float*, int>)Export("tinylid_predict");
        _restrict = (delegate* unmanaged[Cdecl]<nint, float*, byte*, float*, int>)Export("tinylid_restrict");
        var numLanguages = (delegate* unmanaged[Cdecl]<nint, uint>)Export("tinylid_num_languages");
        var language = (delegate* unmanaged[Cdecl]<nint, uint, nint>)Export("tinylid_language");

        var bytes = TinyAsrRecognizer.ReadGzip(modelGzipPath, 16L * 1024 * 1024);
        fixed (byte* data = bytes) _model = load(data, (nuint)bytes.Length);
        if (_model == 0) throw new InvalidDataException("TinyLID could not load its model.");
        try
        {
            var count = numLanguages(_model);
            if (count == 0) throw new InvalidDataException("TinyLID model has no languages.");
            Languages = new string[count];
            for (uint i = 0; i < count; i++)
                Languages[i] = Marshal.PtrToStringUTF8(language(_model, i)) ?? "";
        }
        catch { Dispose(); throw; }

        nint Export(string name) => NativeLibrary.GetExport(library, name);
    }

    internal float[] Predict(short[] pcm)
    {
        var count = Math.Min(pcm.Length, MaxSpeechSamples);
        var audio = new float[count];
        for (var i = 0; i < count; i++) audio[i] = pcm[i] / 32768f;
        var probs = new float[Languages.Length];
        fixed (float* samples = audio)
        fixed (float* output = probs)
        {
            if (_predict(_model, samples, (nuint)count, SampleRate, 0, output) != 0)
                throw new InvalidOperationException("TinyLID could not identify the language.");
        }
        return probs;
    }

    internal float[] Restrict(float[] probs, string allowed)
    {
        var result = new float[probs.Length];
        var codes = System.Text.Encoding.ASCII.GetBytes(allowed + "\0");
        fixed (float* input = probs)
        fixed (float* output = result)
        fixed (byte* langs = codes)
        {
            if (_restrict(_model, input, langs, output) != 0) return probs;
        }
        return result;
    }

    // How sure the top language must be after this much speech (pauses cut):
    // short windows are often unsure or wrong; later checks hear more.
    internal static float MinConfidence(int speechMs)
    {
        if (speechMs < 1000) return 2;
        if (speechMs < 2000) return 0.85f;
        if (speechMs < 5000) return 0.75f;
        if (speechMs < 10000) return 0.6f;
        return 0.5f;
    }

    internal static int NextStep(int speechMs)
    {
        for (var i = 0; i < Steps.Length; i++)
            if (Steps[i] > speechMs) return i;
        return Steps.Length;
    }

    internal static TinyLidVerdict? Verdict(string[] languages, float[] probs, float minProbability)
    {
        if (languages.Length == 0 || probs.Length != languages.Length) return null;
        var top = 0;
        for (var i = 1; i < probs.Length; i++)
            if (probs[i] > probs[top]) top = i;
        var language = languages[top];
        var speech = language is not ("other" or "nospeech");
        return new TinyLidVerdict(language, probs[top], speech && probs[top] >= minProbability);
    }

    // 30 ms frames louder than the noise floor (+12 dB over the 10th percentile,
    // at least −55 dBFS), plus 200 ms around them: pauses and room noise are cut.
    internal static short[] SpeechOnly(IReadOnlyList<short> pcm)
    {
        const int hop = 480;
        var frames = pcm.Count / hop;
        if (frames == 0) return [];
        var db = new float[frames];
        for (var f = 0; f < frames; f++)
        {
            double energy = 0;
            for (var i = 0; i < hop; i++)
            {
                var v = pcm[f * hop + i] / 32768.0;
                energy += v * v;
            }
            db[f] = (float)(10 * Math.Log10(energy / hop + 1e-12));
        }
        var sorted = (float[])db.Clone();
        Array.Sort(sorted);
        var threshold = Math.Max(sorted[(int)(frames * 0.1f)] + 12, -55);
        const int pad = 7;
        var keep = new bool[frames];
        for (var f = 0; f < frames; f++)
        {
            if (db[f] <= threshold) continue;
            for (var g = Math.Max(0, f - pad); g <= Math.Min(frames - 1, f + pad); g++) keep[g] = true;
        }
        var result = new List<short>();
        for (var f = 0; f < frames; f++)
            if (keep[f])
                for (var i = 0; i < hop; i++) result.Add(pcm[f * hop + i]);
        return result.ToArray();
    }

    public void Dispose()
    {
        if (_model != 0) _free(_model);
    }
}
