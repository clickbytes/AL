using System.Diagnostics;

namespace AL.Desktop;

// Echo latency of single typed characters at an empty prompt. The characters are discarded with Ctrl+C afterwards,
// so nothing is executed. The echo is seen as the cursor moving one cell right.
internal static class TypingLatencyPhase
{
    private const string Group = "Typing";
    private static readonly TimeSpan EchoTimeout = TimeSpan.FromSeconds(1);

    internal static async Task RunAsync(BenchContext context, List<BenchMetric> sink, CancellationToken cancellation)
    {
        var count = context.ByProfile(50, 100, 200);
        var echo = new List<double>();
        var lag = new List<double>();
        var timeouts = 0;
        var typed = 0;
        try
        {
            await Task.Delay(200, cancellation); // let the prompt settle
            if (context.Terminal.Controller.Frame is not { Alternate: false } frame)
            {
                sink.Add(BenchMetrics.NotAvailable(Group, "Echo latency", "an application owns the screen"));
                return;
            }
            var baseline = ScreenText.CursorIndex(frame);
            for (var index = 0; index < count; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (index % 20 == 0) context.Report($"Typing {index}/{count}");
                var expected = baseline + index + 1;
                context.Screen.Expect(current => ScreenText.CursorIndex(current) == expected);
                var start = Stopwatch.GetTimestamp();
                if (!await context.Terminal.TypeAsync(((char)('a' + index % 26)).ToString())) break;
                typed++;
                var hit = await context.Screen.WaitAsync(EchoTimeout, cancellation);
                if (hit is { } found)
                {
                    echo.Add(BenchStats.Milliseconds(start, found.Seen));
                    if (found.Drawn is { } drawn) lag.Add(BenchStats.Milliseconds(found.Arrived, drawn));
                }
                else
                {
                    timeouts++;
                    // Re-anchor on the cursor so one lost echo does not fail every later one.
                    if (context.Terminal.Controller.Frame is { } now)
                        baseline = ScreenText.CursorIndex(now) - (index + 1);
                }
                await Task.Delay(15, cancellation);
            }
        }
        finally
        {
            if (typed > 0) await context.Terminal.TypeAsync(BenchShellCommands.Cancel);
            Publish(sink, echo, lag, timeouts);
        }
    }

    private static void Publish(List<BenchMetric> sink, List<double> echo, List<double> lag, int timeouts)
    {
        if (echo.Count == 0) return;
        var summary = BenchStats.Summarize(echo);
        sink.Add(BenchMetrics.Info(Group, "Echo median", summary.Median, "ms"));
        sink.Add(BenchMetrics.Lower(Group, "Echo p95", summary.P95, "ms", BenchThresholds.EchoP95Pass, BenchThresholds.EchoP95Warn));
        sink.Add(BenchMetrics.Info(Group, "Echo p99", summary.P99, "ms"));
        sink.Add(BenchMetrics.Info(Group, "Echo max", summary.Max, "ms"));
        sink.Add(BenchMetrics.Info(Group, "Echo samples", summary.Count, "count"));
        sink.Add(BenchMetrics.Lower(Group, "Echo timeouts", timeouts, "count", 0, 2));
        sink.Add(lag.Count == 0
            ? BenchMetrics.NotAvailable(Group, "Frame to paint median", "the view did not paint during the test")
            : BenchMetrics.Info(Group, "Frame to paint median", BenchStats.Percentile(lag, 50), "ms"));
    }
}
