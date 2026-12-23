namespace VibrationAnomaly;

/// <summary>Learns what normal looks like, then scores how unusual a window is. Higher means stranger.</summary>
public interface IDetector
{
    string Name { get; }
    void Fit(IReadOnlyList<double[]> normal);
    double Score(double[] window);
}

/// <summary>The simple baseline: how many standard deviations the worst feature is from normal.</summary>
public sealed class ZScoreDetector : IDetector
{
    private double[] _mean = Array.Empty<double>();
    private double[] _std = Array.Empty<double>();

    public string Name => "Z-score baseline";

    public void Fit(IReadOnlyList<double[]> normal)
    {
        if (normal.Count < 2) throw new ArgumentException("Need at least two normal windows.");
        var n = normal[0].Length;
        _mean = Enumerable.Range(0, n).Select(j => normal.Average(r => r[j])).ToArray();
        _std = Enumerable.Range(0, n).Select(j => Math.Sqrt(normal.Sum(r => Math.Pow(r[j] - _mean[j], 2)) / (normal.Count - 1))).ToArray();
    }

    public double Score(double[] window)
    {
        if (_mean.Length == 0) throw new InvalidOperationException("Fit the detector first.");
        return window.Select((v, j) => Math.Abs(v - _mean[j]) / Math.Max(_std[j], 1e-9)).Max();
    }
}

/// <summary>Isolation forest: unusual points are separated from the rest by fewer random splits.</summary>
public sealed class IsolationForest : IDetector
{
    private sealed record Node(int Feature, double Split, Node? Left, Node? Right, int Size);

    private readonly int _trees;
    private readonly int _sampleSize;
    private readonly int _seed;
    private readonly List<Node> _forest = new();
    private int _used;

    public IsolationForest(int trees = 100, int sampleSize = 128, int seed = 1)
    {
        if (trees < 1 || sampleSize < 2) throw new ArgumentException("Need at least one tree and a sample size of two.");
        (_trees, _sampleSize, _seed) = (trees, sampleSize, seed);
    }

    public string Name => "Isolation forest";

    public void Fit(IReadOnlyList<double[]> normal)
    {
        if (normal.Count < 2) throw new ArgumentException("Need at least two normal windows.");
        var random = new Random(_seed);
        _used = Math.Min(_sampleSize, normal.Count);
        var limit = (int)Math.Ceiling(Math.Log2(_used));
        _forest.Clear();
        for (var t = 0; t < _trees; t++)
        {
            var rows = Enumerable.Range(0, normal.Count).OrderBy(_ => random.Next()).Take(_used).Select(i => normal[i]).ToList();
            _forest.Add(Build(rows, 0, limit, random));
        }
    }

    private static Node Build(List<double[]> rows, int depth, int limit, Random random)
    {
        var leaf = new Node(-1, 0, null, null, rows.Count);
        if (depth >= limit || rows.Count <= 1) return leaf;

        var usable = Enumerable.Range(0, rows[0].Length).Where(j => rows.Min(r => r[j]) < rows.Max(r => r[j])).ToList();
        if (usable.Count == 0) return leaf;
        var feature = usable[random.Next(usable.Count)];
        double min = rows.Min(r => r[feature]), max = rows.Max(r => r[feature]);
        var split = min + random.NextDouble() * (max - min);

        return new Node(feature, split,
            Build(rows.Where(r => r[feature] < split).ToList(), depth + 1, limit, random),
            Build(rows.Where(r => r[feature] >= split).ToList(), depth + 1, limit, random),
            rows.Count);
    }

    /// <summary>Between 0 and 1. Around 0.5 and below is ordinary; near 1 is very unusual.</summary>
    public double Score(double[] window)
    {
        if (_forest.Count == 0) throw new InvalidOperationException("Fit the detector first.");
        var mean = _forest.Average(tree => PathLength(tree, window, 0));
        return Math.Pow(2, -mean / AveragePath(_used));
    }

    private static double PathLength(Node node, double[] x, int depth) =>
        node.Left is null ? depth + AveragePath(node.Size) : PathLength(x[node.Feature] < node.Split ? node.Left : node.Right!, x, depth + 1);

    private static double AveragePath(int n) => n <= 1 ? 0 : 2 * (Math.Log(n - 1) + 0.5772156649) - 2.0 * (n - 1) / n;
}
