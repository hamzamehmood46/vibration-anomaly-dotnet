using System.Globalization;
using System.Net;
using System.Text;

namespace VibrationAnomaly;

public sealed record WindowResult(double StartSeconds, double Score, bool Flagged, FaultType Truth, string TopFeature);

public sealed record Metrics(int TruePositives, int FalsePositives, int FalseNegatives, int TrueNegatives)
{
    public double Precision => TruePositives + FalsePositives == 0 ? 0 : (double)TruePositives / (TruePositives + FalsePositives);
    public double Recall => TruePositives + FalseNegatives == 0 ? 0 : (double)TruePositives / (TruePositives + FalseNegatives);
    public double F1 => Precision + Recall == 0 ? 0 : 2 * Precision * Recall / (Precision + Recall);
}

public sealed record Detection(
    string Detector, double Threshold, IReadOnlyList<WindowResult> Windows,
    Metrics? Metrics, IReadOnlyList<(FaultType Type, int Caught, int Total)> ByFault);

public static class Analysis
{
    public const double DefaultQuantile = 0.99;

    /// <summary>
    /// Trains on one set of healthy recordings and sets the alarm threshold on a second, separate set,
    /// so the threshold is never chosen by looking at the data being scored.
    /// </summary>
    public static Detection Detect(Recording test, IDetector detector, double quantile = DefaultQuantile, int trainSeed = 1001)
    {
        if (quantile is < 0.5 or > 1) throw new ArgumentOutOfRangeException(nameof(quantile), "Quantile must be 0.5 to 1.");
        var train = Features.Extract(SignalGenerator.Generate(trainSeed, 300));
        var calibrate = Features.Extract(SignalGenerator.Generate(trainSeed + 1, 300));
        detector.Fit(train.Select(w => w.Values).ToList());

        var scores = calibrate.Select(w => detector.Score(w.Values)).OrderBy(s => s).ToList();
        var threshold = scores[Math.Min(scores.Count - 1, (int)Math.Ceiling(quantile * scores.Count) - 1)];

        var mean = Enumerable.Range(0, WindowFeatures.Names.Count).Select(j => train.Average(w => w.Values[j])).ToArray();
        var std = Enumerable.Range(0, WindowFeatures.Names.Count).Select(j => Math.Sqrt(train.Average(w => Math.Pow(w.Values[j] - mean[j], 2)))).ToArray();

        var windows = Features.Extract(test).Select(w =>
        {
            var score = detector.Score(w.Values);
            var seconds = Features.Window / test.SampleRate;
            var truth = test.Faults.FirstOrDefault(f => w.StartSeconds + seconds / 2 >= f.Start && w.StartSeconds + seconds / 2 < f.End)?.Type ?? FaultType.None;
            var top = Enumerable.Range(0, w.Values.Length).MaxBy(j => Math.Abs(w.Values[j] - mean[j]) / Math.Max(std[j], 1e-9));
            return new WindowResult(w.StartSeconds, score, score > threshold, truth, WindowFeatures.Names[top]);
        }).ToList();

        Metrics? metrics = null;
        var byFault = new List<(FaultType, int, int)>();
        if (test.Faults.Count > 0)
        {
            metrics = new Metrics(
                windows.Count(w => w.Flagged && w.Truth != FaultType.None),
                windows.Count(w => w.Flagged && w.Truth == FaultType.None),
                windows.Count(w => !w.Flagged && w.Truth != FaultType.None),
                windows.Count(w => !w.Flagged && w.Truth == FaultType.None));
            byFault = windows.Where(w => w.Truth != FaultType.None).GroupBy(w => w.Truth)
                .Select(g => (g.Key, g.Count(w => w.Flagged), g.Count())).ToList();
        }
        return new Detection(detector.Name, threshold, windows, metrics, byFault);
    }

    public static IDetector[] Detectors() => new IDetector[] { new IsolationForest(), new ZScoreDetector() };

    public static string HtmlReport(IReadOnlyList<Detection> runs)
    {
        static string N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        var b = new StringBuilder("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Vibration anomaly report</title><style>body{font:15px system-ui,sans-serif;max-width:900px;margin:2rem auto;padding:0 1rem}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #ddd;padding:.35rem .5rem;text-align:left}</style></head><body><h1>Vibration anomaly report</h1><p>Synthetic data.</p>");
        foreach (var run in runs)
        {
            b.Append($"<h2>{WebUtility.HtmlEncode(run.Detector)}</h2>");
            if (run.Metrics is { } m) b.Append($"<p>Precision {N(m.Precision)}, recall {N(m.Recall)}, F1 {N(m.F1)}</p>");
            b.Append("<table><tr><th>Time (s)</th><th>Score</th><th>Labelled fault</th><th>Most unusual feature</th></tr>");
            foreach (var w in run.Windows.Where(w => w.Flagged))
                b.Append($"<tr><td>{N(w.StartSeconds)}</td><td>{N(w.Score)}</td><td>{w.Truth}</td><td>{WebUtility.HtmlEncode(w.TopFeature)}</td></tr>");
            b.Append("</table>");
        }
        return b.Append("</body></html>").ToString();
    }
}
