using System.Numerics;

namespace RtlTerminal;

// The NeMo frontend in the Phonon ONNX export and Shenava's phonon_tdt.hpp.
internal static class PhononFeatures
{
    internal const int Bands = 128;
    internal const int Hop = 160;
    private const int FftSize = 512;
    private const int Bins = FftSize / 2 + 1;
    private static readonly (int Start, float[] Weights)[] Filters = BuildFilters();
    private static readonly double[] Window = Enumerable.Range(0, 400)
        .Select(i => 0.5 * (1 - Math.Cos(2 * Math.PI * i / 399))).ToArray();
    private static readonly Complex[] Roots = Enumerable.Range(0, FftSize / 2)
        .Select(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * i / FftSize)).ToArray();

    internal static float[] Compute(float[] pcm)
    {
        int frames = pcm.Length / Hop;
        var features = new float[frames * Bands];
        var padded = new float[pcm.Length + FftSize];
        padded[FftSize / 2] = pcm[0];
        for (int i = 1; i < pcm.Length; i++)
            padded[FftSize / 2 + i] = pcm[i] - 0.97f * pcm[i - 1];

        var spectrum = new Complex[FftSize];
        var power = new double[Bins];
        for (int frame = 0; frame < frames; frame++)
        {
            Array.Clear(spectrum);
            for (int i = 0; i < Window.Length; i++)
                spectrum[i + 56] = padded[frame * Hop + i + 56] * Window[i];
            Transform(spectrum);
            for (int i = 0; i < Bins; i++)
                power[i] = spectrum[i].Real * spectrum[i].Real + spectrum[i].Imaginary * spectrum[i].Imaginary;
            for (int band = 0; band < Bands; band++)
            {
                var (start, weights) = Filters[band];
                double sum = 0;
                for (int i = 0; i < weights.Length; i++)
                    sum += weights[i] * power[start + i];
                features[frame * Bands + band] = (float)Math.Log(sum + 5.960464477539063e-08);
            }
        }
        for (int band = 0; band < Bands; band++)
        {
            double mean = 0;
            for (int offset = band; offset < features.Length; offset += Bands) mean += features[offset];
            mean /= frames;
            double variance = 0;
            for (int offset = band; offset < features.Length; offset += Bands)
            {
                double diff = features[offset] - mean;
                variance += diff * diff;
            }
            double scale = Math.Sqrt(variance / Math.Max(1, frames - 1)) + 1e-5;
            for (int offset = band; offset < features.Length; offset += Bands)
                features[offset] = (float)((features[offset] - mean) / scale);
        }
        return features;
    }

    private static void Transform(Complex[] samples)
    {
        for (int i = 1, j = 0; i < samples.Length; i++)
        {
            int bit = samples.Length >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (samples[i], samples[j]) = (samples[j], samples[i]);
        }
        for (int width = 2; width <= samples.Length; width <<= 1)
            for (int i = 0; i < samples.Length; i += width)
                for (int j = 0; j < width / 2; j++)
                {
                    var a = samples[i + j];
                    var b = samples[i + j + width / 2] * Roots[j * (samples.Length / width)];
                    samples[i + j] = a + b;
                    samples[i + j + width / 2] = a - b;
                }
    }

    private static (int, float[])[] BuildFilters()
    {
        const double logStep = 0.06875177742094912;
        const double frequencyPerBin = 16000.0 / FftSize;
        var maxMel = 15 + Math.Log(8) / logStep;
        var edges = Enumerable.Range(0, Bands + 2).Select(i =>
        {
            var mel = maxMel * i / (Bands + 1);
            return mel < 15 ? mel * (200.0 / 3) : 1000 * Math.Exp((mel - 15) * logStep);
        }).ToArray();
        var filters = new (int, float[])[Bands];
        for (int band = 0; band < Bands; band++)
        {
            double left = edges[band], center = edges[band + 1], right = edges[band + 2];
            int start = (int)Math.Ceiling(left / frequencyPerBin);
            int end = Math.Min(Bins - 1, (int)Math.Floor(right / frequencyPerBin));
            var weights = new float[Math.Max(0, end - start + 1)];
            for (int i = 0; i < weights.Length; i++)
            {
                double hz = (start + i) * frequencyPerBin;
                var weight = hz <= center ? (hz - left) / (center - left) : (right - hz) / (right - center);
                weights[i] = (float)(weight * (2 / (right - left)));
            }
            filters[band] = (start, weights);
        }
        return filters;
    }
}
