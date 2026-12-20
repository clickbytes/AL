using System.Diagnostics;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

internal static class ResourceHistoryChecks
{
    internal static void Run()
    {
        var view = new ResourceHistoryView(Brushes.White, Brushes.Gray, Brushes.Cyan);
        var summary = view.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "ResourceHistorySummary");
        long now = Stopwatch.GetTimestamp();
        view.Update([
            new TerminalResourceSample(now - 90 * Stopwatch.Frequency, 800, 8UL << 20, 500, null),
            new TerminalResourceSample(now - 10 * Stopwatch.Frequency, null, null, null, null),
            new TerminalResourceSample(now, 0, 4UL << 20, 1000, null)
        ]);
        Check(summary.Text?.Contains("Now 0%") == true && summary.Text.Contains("Peak 0%"));
        view.RangeIndex = 1;
        Check(summary.Text?.Contains("Peak 8%") == true && summary.Text.Contains("2 samples"));
        view.Metric = ResourceHistoryMetric.Memory;
        Check(summary.Text?.Contains("Min 4 MiB") == true && summary.Text.Contains("Peak 8 MiB"));
        view.Update([]);
        Check(summary.Text == "No samples in the last 5 min.");
        Console.WriteLine("PASS resource history metric, time range, gaps, zero and reset");
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Resource history did not summarize the selected samples.");
    }
}
