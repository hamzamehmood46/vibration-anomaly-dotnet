using System.Globalization;
using VibrationAnomaly;

try
{
    var command = args.Length > 0 ? args[0] : "";
    if (command is not ("demo" or "analyze"))
    {
        Console.WriteLine("Usage: demo | analyze <signal.csv>  [--severity 1.0] [--quantile 0.99] [--out report.html]");
        return 2;
    }

    string? path = null, html = null;
    double severity = 1, quantile = Analysis.DefaultQuantile;
    for (var i = 1; i < args.Length; i++)
    {
        string Next() => i + 1 < args.Length ? args[++i] : throw new FormatException($"{args[i]} needs a value.");
        switch (args[i])
        {
            case "--out": html = Next(); break;
            case "--severity": severity = double.Parse(Next(), CultureInfo.InvariantCulture); break;
            case "--quantile": quantile = double.Parse(Next(), CultureInfo.InvariantCulture); break;
            default: path = args[i]; break;
        }
    }

    var recording = command == "demo"
        ? SignalGenerator.Sample(severity: severity)
        : SignalCsv.Read(File.OpenText(path ?? throw new FormatException("analyze needs a CSV file.")));

    var runs = Analysis.Detectors().Select(d => Analysis.Detect(recording, d, quantile)).ToList();
    foreach (var run in runs)
    {
        Console.WriteLine($"{run.Detector}: {run.Windows.Count(w => w.Flagged)} of {run.Windows.Count} windows flagged");
        if (run.Metrics is not { } m) continue;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  precision {m.Precision:0.00}, recall {m.Recall:0.00}, F1 {m.F1:0.00}"));
        foreach (var f in run.ByFault) Console.WriteLine($"  {f.Type}: {f.Caught}/{f.Total}");
    }
    if (html is not null) File.WriteAllText(html, Analysis.HtmlReport(runs));
    return 0;
}
catch (Exception ex) when (ex is FormatException or ArgumentException or IOException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
