using System.Diagnostics;

namespace AL.Desktop;

// Cost of working with the buffer the throughput test filled: searching the loaded text and reading an earlier history page.
internal static class BufferPhase
{
    private const string Group = "Buffer";
    private const string Query = "quick";
    private const int Repetitions = 5;

    internal static async Task RunAsync(BenchContext context, List<BenchMetric> sink, CancellationToken cancellation)
    {
        var controller = context.Terminal.Controller;
        if (controller.Frame is not { Alternate: false } frame)
        {
            sink.Add(BenchMetrics.NotAvailable(Group, "Search", "an application owns the screen"));
            return;
        }
        context.Report("Searching the buffer");
        var times = new List<double>();
        var matches = 0;
        for (var index = 0; index < Repetitions; index++)
        {
            var start = Stopwatch.GetTimestamp();
            matches = TerminalSearch.Find(frame, Query).Count;
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        sink.Add(BenchMetrics.Info(Group, "Search median", BenchStats.Percentile(times, 50), "ms"));
        sink.Add(BenchMetrics.Info(Group, "Search matches", matches, "count"));
        sink.Add(BenchMetrics.Info(Group, "Loaded history lines", frame.History.Length, "lines"));
        sink.Add(BenchMetrics.NotAvailable(Group, "Scroll back in view",
            "the scroll position is private to TerminalView; a history page read is measured instead"));

        if (frame.History.Length == 0)
        {
            sink.Add(BenchMetrics.NotAvailable(Group, "History page read", "no scrollback to read"));
            return;
        }
        var reads = new List<double>();
        for (var index = 0; index < 3; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            var start = Stopwatch.GetTimestamp();
            var page = await controller.ReadHistoryAsync(frame.Offset, frame.History.Length);
            if (page is null || page.Evicted) break;
            reads.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        sink.Add(reads.Count == 0
            ? BenchMetrics.NotAvailable(Group, "History page read", "the host returned no earlier page")
            : BenchMetrics.Info(Group, "History page read median", BenchStats.Percentile(reads, 50), "ms"));
    }
}
