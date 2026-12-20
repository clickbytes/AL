using System.Diagnostics;

namespace AL.Desktop;

// Round trip of a command: type "echo <marker>", wait for the marker in the output.
internal static class CommandLatencyPhase
{
    private const string Group = "Command";
    private static readonly TimeSpan Preflight = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Reply = TimeSpan.FromSeconds(3);

    // False when the shell never answered the first command (busy, or not at a prompt): the other shell phases are skipped.
    internal static async Task<bool> RunAsync(BenchContext context, List<BenchMetric> sink, CancellationToken cancellation)
    {
        var repetitions = context.ByProfile(5, 10, 20);
        var latencies = new List<double>();
        var missed = 0;
        try
        {
            // Repetition 0 only proves that the shell answers and warms the path up: it is not measured.
            for (var index = 0; index <= repetitions; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                context.Report($"Command round trip {index}/{repetitions}");
                var prefix = $"AL-RT-{context.Tag}";
                var suffix = $"-{index:00}";
                var marker = prefix + suffix;
                context.Screen.Expect(frame => ScreenText.Contains(frame, marker));
                var start = Stopwatch.GetTimestamp();
                if (!await context.Terminal.TypeAsync(BenchShellCommands.Echo(context.Shell, prefix, suffix)))
                    return false;
                var hit = await context.Screen.WaitAsync(index == 0 ? Preflight : Reply, cancellation);
                if (hit is null)
                {
                    if (index == 0) return false;
                    missed++;
                }
                else if (index > 0) latencies.Add(BenchStats.Milliseconds(start, hit.Value.Seen));
                await Task.Delay(100, cancellation);
            }
            return true;
        }
        finally
        {
            Publish(sink, latencies, missed);
        }
    }

    private static void Publish(List<BenchMetric> sink, List<double> latencies, int missed)
    {
        if (latencies.Count == 0) return;
        var summary = BenchStats.Summarize(latencies);
        sink.Add(BenchMetrics.Info(Group, "Round trip median", summary.Median, "ms"));
        sink.Add(BenchMetrics.Lower(Group, "Round trip p95", summary.P95, "ms",
            BenchThresholds.RoundTripP95Pass, BenchThresholds.RoundTripP95Warn));
        sink.Add(BenchMetrics.Info(Group, "Round trip max", summary.Max, "ms"));
        sink.Add(BenchMetrics.Lower(Group, "Round trips lost", missed, "count", 0, 1));
    }
}
