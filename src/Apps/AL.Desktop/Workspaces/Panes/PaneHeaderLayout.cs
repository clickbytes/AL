namespace AL.Desktop;

/// <summary>What the header says before its title, besides the agent state.</summary>
[Flags]
internal enum PaneHeaderMarks
{
    None = 0,
    ReadOnly = 1,
    Zoomed = 2,
    /// <summary>A state without a writer, such as "Exited" or "Saved layout".</summary>
    Status = 4
}

/// <summary>
/// What a pane header of a width shows. "More", "Close pane" and the title always stay. Narrowing removes the
/// charts, then the values, then the text of the agent state, then the split buttons.
/// </summary>
internal readonly record struct PaneHeaderLayout(bool AgentText, bool TakeControl, bool Splits, bool Values,
    bool Charts)
{
    private const double Padding = 10;
    private const double ButtonWidth = 22;
    private const double TitleWidth = 96;
    // Knowing which account is typed into matters more than the readings.
    private const double AccountTitleWidth = 220;
    private const double AgentTextWidth = 155;
    private const double AgentIconWidth = 24;
    private const double ReadOnlyWidth = 160;
    private const double ZoomedWidth = 60;
    private const double StatusWidth = 110;

    internal static PaneHeaderLayout Arrange(double width, bool accountLabel, PaneHeaderMarks marks, bool agentState,
        ResourceHeaderMode readings)
    {
        var readOnly = marks.HasFlag(PaneHeaderMarks.ReadOnly);
        var required = Padding + (accountLabel ? AccountTitleWidth : TitleWidth) + 2 * ButtonWidth +
            (readOnly ? ReadOnlyWidth : 0) +
            (marks.HasFlag(PaneHeaderMarks.Zoomed) ? ZoomedWidth : 0) +
            (marks.HasFlag(PaneHeaderMarks.Status) ? StatusWidth : 0) +
            (agentState ? AgentIconWidth : 0);
        var takeControl = readOnly && width >= required;
        var splits = width >= required + 2 * ButtonWidth;
        var withSplits = required + 2 * ButtonWidth;
        var textExtra = agentState ? AgentTextWidth - AgentIconWidth : 0;
        var agentText = agentState && splits && width >= withSplits + textExtra;
        var withText = withSplits + textExtra;
        var values = readings != ResourceHeaderMode.Off && splits && width >= withText + ResourceHeaderView.ValuesWidth;
        var charts = values && readings == ResourceHeaderMode.ValuesAndCharts &&
            width >= withText + ResourceHeaderView.ChartsWidth;
        return new(agentText, takeControl, splits, values, charts);
    }
}
