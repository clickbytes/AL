namespace AL.Desktop;

// The shortcut of Close pane and the palette close the active tool first. A palette item retains the
// original tool or screen so an intervening navigation cannot close its replacement.
internal readonly record struct WorkspaceCloseTarget(string? Tool, Guid? Screen)
{
    internal bool Available => Tool is not null || Screen.HasValue;

    /// <summary>The command that closes it.</summary>
    internal string CommandId => Tool is null ? WorkspaceActionIds.PaneClose : ToolCommand;

    private const string ToolCommand = "tool.close";

    internal Task CloseAsync(WorkspaceToolHost pages, IPanes panes, Func<bool> stillSelected, Func<Task> closePane)
    {
        if (Tool is { } tool)
        {
            if (pages.Current == tool) pages.Close(tool);
        }
        else if (Screen is Guid screen && panes.DisplayedScreen == screen && !pages.IsVisible && stillSelected())
            return closePane();
        return Task.CompletedTask;
    }

    internal WorkspaceCommand? Command(Func<Task> close, string shortcut)
    {
        if (Tool is not null) return new($"Close {Tool}", shortcut, close, Id: ToolCommand);
        return Screen.HasValue
            ? new("Close pane", shortcut, close, "detach panel", PaletteCategory.Pane, Id: WorkspaceActionIds.PaneClose)
            : null;
    }
}
