# Vibration Anomaly Detector

Flags early failure signs in vibration data, in .NET 8. Two detectors learn what healthy looks like and are scored against labelled faults.

**[Live demo](https://hamzamehmood46.github.io/vibration-anomaly-dotnet/)** (runs in your browser, nothing is uploaded)

> Educational project on **synthetic data**. The faults are simple simulated signals, so the scores below say nothing about performance on a real machine.

## How it works

1. Cut the signal into one-second windows.
2. Describe each window with 10 numbers: RMS, peak, crest factor, kurtosis and energy in six frequency bands (own FFT).
3. Train on healthy data. Set the alarm threshold on a **second** healthy recording, never on the data being scored.
4. Score an **isolation forest** (written from scratch) and a **z-score baseline** on the same test recording.

## Results

Average over 20 test recordings, each with impacts, imbalance, looseness, a new tone and a sensor dropout:

| Fault strength | Detector | Precision | Recall | F1 |
|---|---|---|---|---|
| 1.0 | Isolation forest | 0.93 | 0.61 | 0.74 |
| 1.0 | Z-score baseline | 0.88 | 1.00 | 0.94 |
| 0.5 | Isolation forest | 0.87 | 0.30 | 0.44 |
| 0.5 | Z-score baseline | 0.87 | 0.90 | 0.88 |
| 0.25 | Isolation forest | 0.82 | 0.20 | 0.31 |
| 0.25 | Z-score baseline | 0.80 | 0.53 | 0.64 |

**The simple baseline wins.** The forest is precise but misses faults that push only one or two features outside the healthy range: it splits only within the range seen in training, so such a window looks much like an ordinary edge value. That is a good reason to measure against a baseline before reaching for a model.

## Run it

```bash
dotnet test
dotnet run --project src/VibrationAnomaly.Cli -- demo --severity 0.5 --out report.html
dotnet run --project src/VibrationAnomaly.Cli -- analyze signal.csv
dotnet run --project src/VibrationAnomaly.Playground
```

CSV input is one value per line, or `time_s,value`. Your own data is compared against the **synthetic** healthy baseline, so treat those results as a demonstration only.

## Limits

No real sensor data, no order tracking or envelope analysis, one channel, and fixed one-second windows.

## License

MIT
