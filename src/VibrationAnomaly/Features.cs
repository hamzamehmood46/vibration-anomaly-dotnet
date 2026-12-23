using System.Numerics;

namespace VibrationAnomaly;

/// <summary>What one window of signal looks like, as a handful of numbers.</summary>
public sealed record WindowFeatures(double StartSeconds, double[] Values)
{
    public static IReadOnlyList<string> Names { get; } = new[]
    {
        "RMS", "Peak", "Crest factor", "Kurtosis",
        "Energy 0-18 Hz", "Energy 18-32 Hz", "Energy 32-90 Hz", "Energy 90-150 Hz", "Energy 150-256 Hz", "Energy 256 Hz and up",
    };
}

public static class Features
{
    public const int Window = 1024;

    private static readonly double[] BandEdges = { 0, 18, 32, 90, 150, 256, double.MaxValue };

    public static IReadOnlyList<WindowFeatures> Extract(Recording recording)
    {
        if (recording.Samples.Length < Window) throw new ArgumentException($"Need at least {Window} samples.");
        var result = new List<WindowFeatures>();
        for (var start = 0; start + Window <= recording.Samples.Length; start += Window)
            result.Add(new WindowFeatures(start / recording.SampleRate, Compute(recording.Samples.AsSpan(start, Window), recording.SampleRate)));
        return result;
    }

    private static double[] Compute(ReadOnlySpan<double> x, double sampleRate)
    {
        double mean = 0;
        foreach (var v in x) mean += v;
        mean /= x.Length;

        double m2 = 0, m4 = 0, peak = 0;
        foreach (var v in x)
        {
            var d = v - mean;
            m2 += d * d;
            m4 += d * d * d * d;
            peak = Math.Max(peak, Math.Abs(d));
        }
        m2 /= x.Length;
        m4 /= x.Length;
        var rms = Math.Sqrt(m2);

        var spectrum = new Complex[x.Length];
        for (var i = 0; i < x.Length; i++) spectrum[i] = (x[i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (x.Length - 1)));
        Fft(spectrum);

        var bands = new double[BandEdges.Length - 1];
        for (var k = 1; k < x.Length / 2; k++)
        {
            var hz = k * sampleRate / x.Length;
            var band = 0;
            while (hz >= BandEdges[band + 1]) band++;
            bands[band] += spectrum[k].Magnitude * spectrum[k].Magnitude / ((double)x.Length * x.Length);
        }

        var values = new double[4 + bands.Length];
        values[0] = rms;
        values[1] = peak;
        values[2] = rms > 1e-12 ? peak / rms : 0;
        values[3] = m2 > 1e-24 ? m4 / (m2 * m2) : 0;
        // A square root keeps one loud band from dwarfing the rest.
        for (var i = 0; i < bands.Length; i++) values[4 + i] = Math.Sqrt(bands[i]);
        return values;
    }

    /// <summary>In-place radix-2 FFT. The length must be a power of two.</summary>
    public static void Fft(Complex[] a)
    {
        var n = a.Length;
        if (n == 0 || (n & (n - 1)) != 0) throw new ArgumentException("Length must be a power of two.");
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j |= bit;
            if (i < j) (a[i], a[j]) = (a[j], a[i]);
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var step = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (var i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (var k = 0; k < len / 2; k++)
                {
                    var u = a[i + k];
                    var v = a[i + k + len / 2] * w;
                    a[i + k] = u + v;
                    a[i + k + len / 2] = u - v;
                    w *= step;
                }
            }
        }
    }
}
