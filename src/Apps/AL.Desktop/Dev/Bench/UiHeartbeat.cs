using System.Diagnostics;
using Avalonia.Threading;

namespace AL.Desktop;

// Measures how long the UI thread takes to pick up work: a background loop posts a tiny job every few
// milliseconds and records the time from posting to running. A stall of the UI thread shows up as one long delay.
internal sealed class UiHeartbeat
{
    private const int IntervalMilliseconds = 4;
    private readonly List<double> delays = [];
    private CancellationTokenSource? stop;
    private Task? loop;

    internal static bool Available => Avalonia.Application.Current is not null;

    internal void Start()
    {
        if (loop is not null) return;
        stop = new CancellationTokenSource();
        var token = stop.Token;
        loop = Task.Run(() => LoopAsync(token));
    }

    private async Task LoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var posted = Stopwatch.GetTimestamp();
                var ran = await Dispatcher.UIThread.InvokeAsync(Stopwatch.GetTimestamp, DispatcherPriority.Input);
                lock (delays) delays.Add(BenchStats.Milliseconds(posted, ran));
                await Task.Delay(IntervalMilliseconds, token);
            }
        }
        catch (OperationCanceledException) { }
    }

    // Stops the loop and returns the delays (milliseconds) collected so far.
    internal async Task<IReadOnlyList<double>> StopAsync()
    {
        stop?.Cancel();
        if (loop is not null)
        {
            try { await loop; }
            catch (Exception) { /* the dispatcher shut down: keep what was measured */ }
        }
        stop?.Dispose();
        stop = null;
        loop = null;
        lock (delays) return delays.ToArray();
    }

    // Metrics for a series of delays. The stall threshold applies to the worst delay and to how many exceed 50 ms.
    internal static IReadOnlyList<BenchMetric> Metrics(IReadOnlyList<double> delays, string group, string label)
    {
        if (delays.Count == 0)
            return [BenchMetrics.NotAvailable(group, label, "no samples (the UI thread was not reachable)")];
        var summary = BenchStats.Summarize(delays);
        var stalls = delays.Count(delay => delay > BenchThresholds.StallMilliseconds);
        return
        [
            BenchMetrics.Info(group, label + " p50", summary.Median, "ms"),
            BenchMetrics.Info(group, label + " p95", summary.P95, "ms"),
            BenchMetrics.Lower(group, label + " max", summary.Max, "ms", BenchThresholds.UiStallPass, BenchThresholds.UiStallWarn),
            BenchMetrics.Lower(group, $"{label} stalls >{BenchThresholds.StallMilliseconds:0} ms", stalls, "count",
                BenchThresholds.UiStallCountPass, BenchThresholds.UiStallCountWarn),
            BenchMetrics.Info(group, label + " samples", summary.Count, "count")
        ];
    }
}
