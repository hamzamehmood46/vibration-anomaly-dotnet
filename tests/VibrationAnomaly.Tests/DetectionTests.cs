using System.Numerics;

namespace VibrationAnomaly.Tests;

public class DetectionTests
{
    [Fact]
    public void Fft_puts_a_pure_tone_in_its_bin()
    {
        var x = Enumerable.Range(0, 64).Select(i => new Complex(Math.Sin(2 * Math.PI * 5 * i / 64.0), 0)).ToArray();
        Features.Fft(x);
        Assert.Equal(32, x[5].Magnitude, 6);
        Assert.All(Enumerable.Range(0, 32).Where(k => k != 5), k => Assert.True(x[k].Magnitude < 1e-9));
    }

    [Fact]
    public void Fft_rejects_lengths_that_are_not_powers_of_two()
        => Assert.Throws<ArgumentException>(() => Features.Fft(new Complex[10]));

    [Fact]
    public void A_sine_has_the_textbook_rms_and_crest_factor()
    {
        var samples = Enumerable.Range(0, 1024).Select(i => 2 * Math.Sin(2 * Math.PI * 25 * i / 1024.0)).ToArray();
        var f = Features.Extract(new Recording(1024, samples, Array.Empty<FaultInterval>())).Single().Values;
        Assert.Equal(Math.Sqrt(2), f[0], 3);
        Assert.Equal(Math.Sqrt(2), f[2], 2);
        Assert.Equal(1.5, f[3], 2);
        Assert.Equal(5, Enumerable.Range(4, 6).MaxBy(j => f[j]));
    }

    [Fact]
    public void Generator_is_repeatable()
        => Assert.Equal(SignalGenerator.Sample(3).Samples, SignalGenerator.Sample(3).Samples);

    [Theory]
    [InlineData(0)]
    [InlineData(1801)]
    public void Generator_rejects_bad_lengths(int seconds)
        => Assert.Throws<ArgumentOutOfRangeException>(() => SignalGenerator.Generate(1, seconds));

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void Baseline_finds_clear_faults_without_many_false_alarms(int seed)
    {
        var m = Analysis.Detect(SignalGenerator.Sample(seed), new ZScoreDetector()).Metrics!;
        Assert.True(m.Recall >= 0.9, $"recall {m.Recall}");
        Assert.True(m.Precision >= 0.7, $"precision {m.Precision}");
    }

    // A documented limitation, not a goal: the forest is precise but misses faults that only move one or two features.
    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void Isolation_forest_is_precise_but_recalls_less_than_the_baseline(int seed)
    {
        var recording = SignalGenerator.Sample(seed);
        var forest = Analysis.Detect(recording, new IsolationForest()).Metrics!;
        var baseline = Analysis.Detect(recording, new ZScoreDetector()).Metrics!;
        Assert.True(forest.Precision >= 0.9, $"precision {forest.Precision}");
        Assert.True(forest.Recall < baseline.Recall);
    }

    [Fact]
    public void Weak_faults_are_harder_to_find_than_strong_ones()
    {
        var strong = Analysis.Detect(SignalGenerator.Sample(severity: 1), new ZScoreDetector()).Metrics!;
        var weak = Analysis.Detect(SignalGenerator.Sample(severity: 0.1), new ZScoreDetector()).Metrics!;
        Assert.True(weak.Recall < strong.Recall);
    }

    [Fact]
    public void Healthy_data_raises_few_alarms()
    {
        foreach (var detector in Analysis.Detectors())
        {
            var run = Analysis.Detect(SignalGenerator.Generate(77, 300), detector);
            Assert.Null(run.Metrics);
            Assert.InRange(run.Windows.Count(w => w.Flagged), 0, 15);
        }
    }

    [Fact]
    public void Metrics_are_computed_from_the_counts()
    {
        var m = new Metrics(8, 2, 4, 86);
        Assert.Equal(0.8, m.Precision, 6);
        Assert.Equal(8.0 / 12, m.Recall, 6);
        Assert.Equal(2 * 0.8 * (8.0 / 12) / (0.8 + 8.0 / 12), m.F1, 6);
        Assert.Equal(0, new Metrics(0, 0, 0, 1).F1);
    }

    [Fact]
    public void Scoring_before_fitting_is_an_error()
    {
        Assert.Throws<InvalidOperationException>(() => new ZScoreDetector().Score(new double[1]));
        Assert.Throws<InvalidOperationException>(() => new IsolationForest().Score(new double[1]));
    }

    [Fact]
    public void Isolation_forest_scores_an_outlier_higher()
    {
        var random = new Random(1);
        var normal = Enumerable.Range(0, 200).Select(_ => new[] { random.NextDouble(), random.NextDouble() }).ToList();
        var forest = new IsolationForest();
        forest.Fit(normal);
        Assert.True(forest.Score(new[] { 9.0, 9.0 }) > forest.Score(new[] { 0.5, 0.5 }));
    }

    [Fact]
    public void Csv_reads_values_and_takes_the_sample_rate_from_time()
    {
        var r = SignalCsv.Read(new StringReader("time_s,value\n0,1\n0.01,2\n0.02,3\n"));
        Assert.Equal(new double[] { 1, 2, 3 }, r.Samples);
        Assert.Equal(100, r.SampleRate, 3);
    }

    [Theory]
    [InlineData("1\n2\noops\n", "Line 3")]
    [InlineData("", "No samples")]
    public void Csv_errors_are_clear(string text, string expected)
        => Assert.Contains(expected, Assert.Throws<FormatException>(() => SignalCsv.Read(new StringReader(text))).Message);

    [Fact]
    public void Too_short_a_recording_is_rejected()
        => Assert.Throws<ArgumentException>(() => Features.Extract(new Recording(1024, new double[10], Array.Empty<FaultInterval>())));
}
