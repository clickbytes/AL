namespace AL.Desktop;

/// <summary>What the commands of a window run.</summary>
internal sealed record WindowActions
{
    internal required Action Close { get; init; }
    internal required Action Open { get; init; }
    internal required Func<bool> SessionTabsShown { get; init; }
    internal required Action<bool> ShowSessionTabs { get; init; }
    internal required Action ToggleExplorer { get; init; }
    internal required Action ToggleFullScreen { get; init; }
}

/// <summary>The window and what is around its screens.</summary>
internal sealed class WindowCommandSource(WindowActions actions)
{
    internal IEnumerable<WorkspaceCommand> Close(CommandContext context)
    {
        yield return new("Close window", "", CommandSteps.Immediate(actions.Close), "exit", PaletteCategory.Window,
            context.SessionLabel, Id: "window.close");
    }

    internal IEnumerable<WorkspaceCommand> SessionTabs(CommandContext context) =>
        WorkspacePalette.TabVisibility(actions.SessionTabsShown(), actions.ShowSessionTabs);

    internal IEnumerable<WorkspaceCommand> Surroundings(CommandContext context)
    {
        yield return new("Show or hide Explorer", "", CommandSteps.Immediate(actions.ToggleExplorer),
            "sidebar toggle session overview", PaletteCategory.App, Id: WorkspaceActionIds.Explorer);
        yield return new("Toggle full screen", "", CommandSteps.Immediate(actions.ToggleFullScreen),
            Category: PaletteCategory.Window, Id: WorkspaceActionIds.FullScreen);
    }

    internal IEnumerable<WorkspaceCommand> NewWindow(CommandContext context)
    {
        yield return new("New window", "", CommandSteps.Immediate(actions.Open), Category: PaletteCategory.Window,
            Id: "window.new");
    }
}
