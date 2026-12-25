using AL.Desktop;

internal static class PaneHeaderLayoutChecks
{
    internal static void Run()
    {
        // One case on each side of every threshold: splits, values and charts.
        foreach (var (width, account, splits, values, charts) in new[]
        {
            (193, false, false, false, false), (194, false, true, false, false), (347, false, true, false, false),
            (348, false, true, true, false), (429, false, true, true, false), (430, false, true, true, true),
            (317, true, false, false, false), (318, true, true, false, false), (472, true, true, true, false),
            (553, true, true, true, false), (554, true, true, true, true)
        })
        {
            var layout = Arrange(width, account);
            Check(layout.Splits == splits && layout.Values == values && layout.Charts == charts,
                $"width {width}, account {account}: {layout}");
        }

        // The text of the agent state leaves before the split buttons and after the values.
        Check(Arrange(217, agent: true) is { Splits: false, AgentText: false } &&
            Arrange(218, agent: true) is { Splits: true, AgentText: false } &&
            Arrange(349, agent: true) is { AgentText: true, Values: false } &&
            Arrange(502, agent: true) is { Values: false } && Arrange(503, agent: true) is { Values: true },
            "agent state thresholds");
        Check(Arrange(309, marks: PaneHeaderMarks.ReadOnly) is { TakeControl: false, Splits: false } &&
            Arrange(310, marks: PaneHeaderMarks.ReadOnly) is { TakeControl: true, Splits: false } &&
            Arrange(354, marks: PaneHeaderMarks.ReadOnly) is { TakeControl: true, Splits: true },
            "read-only thresholds");
        Check(!Arrange(253, marks: PaneHeaderMarks.Zoomed).Splits && Arrange(254, marks: PaneHeaderMarks.Zoomed).Splits,
            "the zoom mark adds its width");
        Check(!Arrange(303, marks: PaneHeaderMarks.Status).Splits && Arrange(304, marks: PaneHeaderMarks.Status).Splits,
            "a state without a writer adds its width");
        Check(Arrange(600, readings: ResourceHeaderMode.Values) is { Values: true, Charts: false } &&
            Arrange(600, readings: ResourceHeaderMode.Off) is { Values: false, Charts: false }, "the readings mode");
        Console.WriteLine("Pane header layout tests passed.");

        static PaneHeaderLayout Arrange(double width, bool account = false, PaneHeaderMarks marks = PaneHeaderMarks.None,
            bool agent = false, ResourceHeaderMode readings = ResourceHeaderMode.ValuesAndCharts) =>
            PaneHeaderLayout.Arrange(width, account, marks, agent, readings);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
