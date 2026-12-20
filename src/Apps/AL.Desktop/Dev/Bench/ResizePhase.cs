using System.Diagnostics;

namespace AL.Desktop;

// Reflow after a resize: shrink the terminal grid, time the frame with the new size, then restore the original grid.
internal static class ResizePhase
{
    private const string Group = "Resize";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    internal static async Task RunAsync(BenchContext context, List<BenchMetric> sink, CancellationToken cancellation)
    {
        var controller = context.Terminal.Controller;
        if (controller.Frame is not { Alternate: false } frame)
        {
            sink.Add(BenchMetrics.NotAvailable(Group, "Reflow", "an application owns the screen"));
            return;
        }
        var original = (frame.Columns, frame.Rows);
        var smaller = (Columns: Math.Max(20, original.Columns - 20), Rows: Math.Max(5, original.Rows - 4));
        if (smaller == original)
        {
            sink.Add(BenchMetrics.NotAvailable(Group, "Reflow", "the terminal is already at the minimum size"));
            return;
        }
        context.Report("Resizing");
        double? shrink = null, restore = null;
        try { shrink = await MeasureAsync(context, smaller, cancellation); }
        finally
        {
            // Always put the grid back, even when the run is cancelled.
            restore = await MeasureAsync(context, original, CancellationToken.None);
        }
        // A restore time is only meaningful when the shrink was seen; otherwise the frame never left the original size.
        if (shrink is null) restore = null;
        sink.Add(shrink is { } shrunk
            ? BenchMetrics.Lower(Group, "Reflow shrink", shrunk, "ms", BenchThresholds.ReflowPass, BenchThresholds.ReflowWarn)
            : BenchMetrics.NotAvailable(Group, "Reflow shrink", "no frame with the new size within 3 s"));
        sink.Add(restore is { } restored
            ? BenchMetrics.Lower(Group, "Reflow restore", restored, "ms", BenchThresholds.ReflowPass, BenchThresholds.ReflowWarn)
            : BenchMetrics.NotAvailable(Group, "Reflow restore", "no frame with the original size within 3 s"));
    }

    // Milliseconds until a frame with the wanted grid is on screen; null when it never came.
    private static async Task<double?> MeasureAsync(BenchContext context, (int Columns, int Rows) grid, CancellationToken cancellation)
    {
        context.Screen.Expect(frame => frame.Columns == grid.Columns && frame.Rows == grid.Rows);
        var start = Stopwatch.GetTimestamp();
        await context.Terminal.Controller.ResizeAsync(grid);
        var hit = await context.Screen.WaitAsync(Timeout, cancellation);
        return hit is { } found ? BenchStats.Milliseconds(start, found.Seen) : null;
    }
}
