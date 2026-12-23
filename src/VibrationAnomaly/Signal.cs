using System.Globalization;

namespace VibrationAnomaly;

public enum FaultType { None, Impacts, Imbalance, Looseness, NewTone, Dropout }

/// <summary>A labelled fault between two times, used to score the detectors.</summary>
public sealed record FaultInterval(double Start, double End, FaultType Type);

public sealed record Recording(double SampleRate, double[] Samples, IReadOnlyList<FaultInterval> Faults)
{
    public double Seconds => Samples.Length / SampleRate;
}

/// <summary>Synthetic vibration from a rotating part: a 25 Hz shaft, two harmonics and noise.</summary>
public static class SignalGenerator
{
    public const int SampleRate = 1024;

    public static Recording Generate(int seed, int seconds, IReadOnlyList<FaultInterval>? faults = null, double severity = 1.0)
    {
        if (seconds is < 1 or > 1800) throw new ArgumentOutOfRangeException(nameof(seconds), "Seconds must be 1 to 1800.");
        faults ??= Array.Empty<FaultInterval>();
        var random = new Random(seed);
        var samples = new double[seconds * SampleRate];
        var drift = 1.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            // Normal operation is not perfectly steady: amplitude wanders a little from second to second.
            if (i % SampleRate == 0) drift = 1 + 0.08 * Gaussian(random);
            var value = drift * (Sine(25, t) + 0.3 * Sine(50, t) + 0.15 * Sine(75, t)) + 0.2 * Gaussian(random);

            foreach (var f in faults)
            {
                if (t < f.Start || t >= f.End) continue;
                switch (f.Type)
                {
                    case FaultType.Impacts:
                        var since = t % (1.0 / 7);
                        value += severity * 2.0 * Math.Exp(-since * 250) * Sine(310, since);
                        break;
                    case FaultType.Imbalance: value += severity * 0.5 * Sine(25, t); break;
                    case FaultType.Looseness: value += severity * (0.35 * Sine(12.5, t) + 0.35 * Sine(100, t)); break;
                    case FaultType.NewTone: value += severity * 0.35 * Sine(180, t); break;
                    case FaultType.Dropout: value = 0; break;
                }
            }
            samples[i] = value;
        }
        return new Recording(SampleRate, samples, faults);
    }

    /// <summary>A two-minute test recording with one of each fault.</summary>
    public static Recording Sample(int seed = 11, double severity = 1.0) => Generate(seed, 120, new[]
    {
        new FaultInterval(20, 26, FaultType.Impacts),
        new FaultInterval(40, 46, FaultType.Imbalance),
        new FaultInterval(60, 66, FaultType.Looseness),
        new FaultInterval(80, 86, FaultType.NewTone),
        new FaultInterval(100, 104, FaultType.Dropout),
    }, severity);

    private static double Sine(double hz, double t) => Math.Sin(2 * Math.PI * hz * t);

    private static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}

public static class SignalCsv
{
    /// <summary>One value per line, or time_s,value. A header row is optional.</summary>
    public static Recording Read(TextReader reader, double sampleRate = SignalGenerator.SampleRate)
    {
        var values = new List<double>();
        var times = new List<double>();
        var line = 0;
        while (reader.ReadLine() is { } raw)
        {
            line++;
            var text = raw.Trim();
            if (text.Length == 0) continue;
            var parts = text.Split(',');
            if (!double.TryParse(parts[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v))
            {
                if (line == 1) continue;
                throw new FormatException($"Line {line}: could not read a number from '{text}'.");
            }
            values.Add(v);
            if (parts.Length > 1 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var t)) times.Add(t);
        }
        if (values.Count == 0) throw new FormatException("No samples found.");
        if (times.Count > 1 && times[1] > times[0]) sampleRate = 1 / (times[1] - times[0]);
        return new Recording(sampleRate, values.ToArray(), Array.Empty<FaultInterval>());
    }
}
