namespace RtlTerminal;

internal sealed class VoiceSegments
{
    // Use a peak check and 500 ms pre-roll when applying the configured pause and level.
    private const int FrameSize = VoiceRecording.SampleRate / 10;
    private const int PreRoll = VoiceRecording.SampleRate / 2;
    private readonly int _pauseSamples;
    private readonly double _threshold;
    private int _offset, _silence, _earliestStart;
    private int _start = -1;
    private bool _emitted;

    internal VoiceSegments(VoiceCaptureSettings? settings = null)
    {
        var capture = (settings ?? VoiceCaptureSettings.Default).Validated();
        _pauseSamples = VoiceRecording.SampleRate * capture.PauseMilliseconds / 1000;
        _threshold = Math.Pow(10, capture.ThresholdDb / 20.0);
    }

    internal static IEnumerable<short[]> Split(short[] pcm) => new VoiceSegments().Take(pcm, pcm.Length, final: true);

    internal static short[] PrepareForRecognition(short[] pcm)
    {
        // The recorder already split this utterance using the selected threshold.
        // Keep the full utterance and boost it only if it is uniformly quiet.
        var normal = new VoiceSegments();
        for (int offset = 0; offset < pcm.Length; offset += FrameSize)
            if (normal.HasSpeech(pcm.AsSpan(offset, Math.Min(FrameSize, pcm.Length - offset)))) return pcm;
        return HasInputSignal(pcm) ? AmplifyQuietInput(pcm) : [];
    }

    internal IEnumerable<short[]> Take(short[] pcm, int length, bool final)
    {
        while (_offset < length && (final || length - _offset >= FrameSize))
        {
            int offset = _offset;
            int count = Math.Min(FrameSize, length - offset);
            _offset += count;
            if (HasSpeech(pcm.AsSpan(offset, count)))
            {
                if (_start < 0) _start = Math.Max(_earliestStart, offset - PreRoll);
                _silence = 0;
                continue;
            }
            if (_start < 0) continue;
            _silence += count;
            if (_silence < _pauseSamples) continue;
            var segment = pcm[_start.._offset];
            _emitted = true;
            _start = -1;
            _silence = 0;
            _earliestStart = _offset;
            yield return segment;
        }
        if (!final) yield break;
        if (_start >= 0 && length - _start >= VoiceRecording.SampleRate / 20)
        {
            var tail = pcm[_start..length];
            _start = -1;
            _emitted = true;
            yield return tail;
            yield break;
        }
        if (_emitted) yield break;

        // A quiet microphone can capture real speech below the fixed pause-detection threshold.
        const int fallbackSize = VoiceRecording.SampleRate * 20;
        for (int offset = 0; offset < length; offset += fallbackSize)
        {
            var quiet = pcm[offset..Math.Min(offset + fallbackSize, length)];
            if (HasInputSignal(quiet))
                yield return AmplifyQuietInput(quiet);
        }
    }

    internal static bool HasInputSignal(ReadOnlySpan<short> samples)
    {
        int min = short.MaxValue, max = short.MinValue;
        foreach (var sample in samples)
        {
            min = Math.Min(min, sample);
            max = Math.Max(max, sample);
            if (max - min >= 8) return true;
        }
        return false;
    }

    private static short[] AmplifyQuietInput(short[] frames)
    {
        long sum = 0;
        int min = short.MaxValue, max = short.MinValue;
        foreach (var sample in frames)
        {
            sum += sample;
            min = Math.Min(min, sample);
            max = Math.Max(max, sample);
        }
        var mean = (double)sum / frames.Length;
        var gain = Math.Min(64, 15000 / Math.Max(max - mean, mean - min));
        for (int i = 0; i < frames.Length; i++)
            frames[i] = (short)((frames[i] - mean) * gain);
        return frames;
    }

    private bool HasSpeech(ReadOnlySpan<short> frame)
    {
        double energy = 0, peak = 0;
        foreach (var sample in frame)
        {
            double magnitude = Math.Abs(sample / 32768.0);
            energy += magnitude * magnitude;
            peak = Math.Max(peak, magnitude);
        }
        return peak >= 8 * _threshold || Math.Sqrt(energy / frame.Length) >= _threshold;
    }
}
