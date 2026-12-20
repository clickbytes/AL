using System.Diagnostics;

namespace AL.Desktop;

// Turns the terminal resource history and the app process snapshots into metrics.
internal static class BenchResources
{
    private const string Group = "Resources";
    private const double Mebibyte = 1024 * 1024;

    internal static IReadOnlyList<BenchMetric> Summarize(IReadOnlyList<TerminalResourceSample> history, long windowStart,
        long windowEnd, ProcessSnapshot before, ProcessSnapshot after, IReadOnlyList<ProcessSnapshot> samples, bool soak)
    {
        var metrics = new List<BenchMetric>();
        var window = history.Where(sample => sample.Timestamp >= windowStart && sample.Timestamp <= windowEnd).ToArray();
        AddTerminal(metrics, window);
        AddApp(metrics, before, after);
        if (soak) AddTrend(metrics, window, windowStart, samples);
        return metrics;
    }

    private static void AddTerminal(List<BenchMetric> metrics, TerminalResourceSample[] window)
    {
        var cpu = window.Where(sample => sample.CpuBasisPoints is not null).Select(sample => sample.CpuBasisPoints!.Value / 100.0).ToArray();
        if (cpu.Length == 0)
        {
            metrics.Add(BenchMetrics.NotAvailable(Group, "Terminal CPU avg", "no resource samples in the test window"));
            metrics.Add(BenchMetrics.NotAvailable(Group, "Terminal CPU peak", "no resource samples in the test window"));
        }
        else
        {
            metrics.Add(BenchMetrics.Info(Group, "Terminal CPU avg", cpu.Average(), "%"));
            metrics.Add(BenchMetrics.Info(Group, "Terminal CPU peak", cpu.Max(), "%"));
        }
        var commit = window.Where(sample => sample.CurrentCommitBytes is not null).Select(sample => (double)sample.CurrentCommitBytes!.Value).ToArray();
        metrics.Add(commit.Length == 0
            ? BenchMetrics.NotAvailable(Group, "Terminal commit peak", "no commit samples in the test window")
            : BenchMetrics.Info(Group, "Terminal commit peak", commit.Max() / Mebibyte, "MiB"));
        var job = window.Where(sample => sample.PeakJobMemoryBytes is not null).Select(sample => (double)sample.PeakJobMemoryBytes!.Value).ToArray();
        metrics.Add(job.Length == 0
            ? BenchMetrics.NotAvailable(Group, "Terminal job memory peak", "no job memory samples in the test window")
            : BenchMetrics.Info(Group, "Terminal job memory peak", job.Max() / Mebibyte, "MiB"));
    }

    private static void AddApp(List<BenchMetric> metrics, ProcessSnapshot before, ProcessSnapshot after)
    {
        metrics.Add(BenchMetrics.Info(Group, "App working set after", after.WorkingSet / Mebibyte, "MiB"));
        metrics.Add(BenchMetrics.Info(Group, "App working set delta", (after.WorkingSet - before.WorkingSet) / Mebibyte, "MiB"));
        metrics.Add(BenchMetrics.Info(Group, "App managed memory after GC", after.Managed / Mebibyte, "MiB"));
        metrics.Add(BenchMetrics.Info(Group, "App managed memory delta", (after.Managed - before.Managed) / Mebibyte, "MiB"));
        metrics.Add(BenchMetrics.Info(Group, "App handles after", after.Handles, "count"));
        metrics.Add(BenchMetrics.Lower(Group, "App handles delta", after.Handles - before.Handles, "count",
            BenchThresholds.HandleLeakPass, BenchThresholds.HandleLeakWarn));
        metrics.Add(BenchMetrics.Info(Group, "App threads delta", after.Threads - before.Threads, "count"));
    }

    private static void AddTrend(List<BenchMetric> metrics, TerminalResourceSample[] window, long windowStart,
        IReadOnlyList<ProcessSnapshot> samples)
    {
        var working = BenchStats.SlopePerMinute(samples.Select(sample => (sample.Seconds, sample.WorkingSet / Mebibyte)).ToArray());
        metrics.Add(working is { } slope
            ? BenchMetrics.Lower(Group, "App working set trend", slope, "MiB/min",
                BenchThresholds.MemorySlopePass, BenchThresholds.MemorySlopeWarn)
            : BenchMetrics.NotAvailable(Group, "App working set trend", "fewer than two samples"));
        var commit = BenchStats.SlopePerMinute(window.Where(sample => sample.CurrentCommitBytes is not null)
            .Select(sample => (Stopwatch.GetElapsedTime(windowStart, sample.Timestamp).TotalSeconds,
                sample.CurrentCommitBytes!.Value / Mebibyte)).ToArray());
        metrics.Add(commit is { } terminalSlope
            ? BenchMetrics.Info(Group, "Terminal commit trend", terminalSlope, "MiB/min")
            : BenchMetrics.NotAvailable(Group, "Terminal commit trend", "fewer than two commit samples"));
    }
}
