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
        view.Metric = ResourceHistoryMetric.Both;
        Check(summary.Text?.Contains("Peak 8%") == true && summary.Text.Contains("Memory (right): 4 MiB"));
        view.Metric = ResourceHistoryMetric.Memory;
        view.Update([]);
        Check(summary.Text == "No samples in the last 5 min.");
        Console.WriteLine("PASS resource history metric, time range, gaps, zero and reset");
        CheckPanePin();
    }

    private static void CheckPanePin()
    {
        var first = new Pane(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon,
            null, ConnectedFixture.Agents);
        var second = new Pane(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon,
            null, ConnectedFixture.Agents);
        try
        {
            first.ToggleResourceHistoryPin(ResourceHistoryMetric.Both, 1);
            if (first.PinnedResourceHistory is not { IsHitTestVisible: false, Metric: ResourceHistoryMetric.Both, RangeIndex: 1 } overlay ||
                second.PinnedResourceHistory is not null)
                throw new InvalidOperationException("The graph pin must belong to one pane and leave pointer input available.");
            var now = Stopwatch.GetTimestamp();
            first.UpdatePinnedResourceHistory([new(now, 800, 8UL << 20, null)], now);
            var summary = overlay.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "ResourceHistorySummary");
            Check(summary.Text == "CPU 8% · Memory 8 MiB");
            first.ToggleResourceHistoryPin(ResourceHistoryMetric.Both, 1);
            Check(first.PinnedResourceHistory is null);
            Console.WriteLine("PASS pane-local resource graph pin, live readings and pointer transparency");
        }
        finally
        {
            first.DisposeAsync().AsTask().GetAwaiter().GetResult();
            second.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Resource history did not summarize the selected samples.");
    }
}
