namespace AL.Desktop;

internal static class PanePalette
{
    internal static IEnumerable<WorkspaceCommand> Navigation(Guid paneId, WorkspaceLayout? layout, WorkspaceNode? visible,
        Func<Guid, Task> focus, Func<PaneDirection, Task> resize, Func<Task> zoom, Func<Task> equalize)
    {
        foreach (var direction in Enum.GetValues<PaneDirection>())
        {
            var neighbor = visible is null ? null : PaneGeometry.FindNeighbor(visible, paneId, direction);
            var variant = direction.ToString().ToLowerInvariant();
            yield return new($"Focus {variant}", "", () => neighbor is null ? Task.CompletedTask : focus(neighbor.PaneId),
                "pane panel", PaletteCategory.Pane, TargetId: paneId,
                UnavailableReason: neighbor is not null ? null : visible is WorkspaceSplit ? $"No pane to the {variant}."
                    : CommandAvailability.OnlyOnePane,
                Id: WorkspaceActionIds.PaneFocus, Variant: variant);
        }
        foreach (var variant in new[] { "next", "previous" })
        {
            var destination = visible is null ? null : VisiblePanes.Cycle(visible, paneId, variant == "previous");
            yield return new($"Focus {variant} pane", "", () => destination is Guid id ? focus(id) : Task.CompletedTask,
                "cycle terminal switch", PaletteCategory.Pane, TargetId: paneId,
                UnavailableReason: destination is null ? CommandAvailability.OnlyOnePane : null,
                Id: WorkspaceActionIds.PaneCycle, Variant: variant);
        }
        foreach (var direction in Enum.GetValues<PaneDirection>())
        {
            var variant = direction.ToString().ToLowerInvariant();
            yield return new($"Resize pane {variant}", "", () => resize(direction), "pane panel divider",
                PaletteCategory.Pane, TargetId: paneId,
                UnavailableReason: layout?.Root is not WorkspaceSplit ? CommandAvailability.SplitFirst
                    : layout.TryResizeToward(paneId, direction, 1, out _) ? null : "No split to resize.",
                Id: WorkspaceActionIds.PaneResize, Variant: variant);
        }
        yield return new("Zoom pane", "", zoom, "maximize restore", PaletteCategory.Pane,
            TargetId: paneId, Id: WorkspaceActionIds.PaneZoom);
        yield return new("Make panes equal", "", equalize, "equalize balance splits", PaletteCategory.Pane,
            TargetId: paneId, UnavailableReason: layout?.Root is WorkspaceSplit ? null : CommandAvailability.SplitFirst,
            Id: WorkspaceActionIds.PaneEqualize);
    }

    internal static IEnumerable<WorkspaceCommand> Layout(int paneCount, IReadOnlyList<PaneScreenChoice> screens,
        bool running, Func<WorkspaceAxis, Task> split, Func<PaneDestination, Task> move, Action swap)
    {
        var idle = running ? null : CommandAvailability.NoTerminal;
        yield return new("Split right", "", () => split(WorkspaceAxis.Horizontal),
            "split pane horizontal", PaletteCategory.Pane, Id: WorkspaceActionIds.PaneSplitRight);
        yield return new("Split down", "", () => split(WorkspaceAxis.Vertical),
            "split pane vertical", PaletteCategory.Pane, Id: WorkspaceActionIds.PaneSplitDown);
        foreach (var screen in screens)
            yield return new($"Move pane to {screen.Title}", "",
                () => move(new(screen.Screen, InNewWindow: false)), Category: PaletteCategory.Pane,
                UnavailableReason: idle ?? (screen.Full ? "No room" : null),
                Id: "pane.move", Variant: screen.Screen.ToString("N"));
        yield return new("Move pane to new screen", "", () => move(PaneDestination.NewScreen),
            Category: PaletteCategory.Pane,
            UnavailableReason: idle ?? (paneCount < 2 ? CommandAvailability.OnlyOnePane : null),
            Id: "pane.move", Variant: "screen");
        yield return new("Move pane to new window", "", () => move(PaneDestination.NewWindow),
            Category: PaletteCategory.Pane, UnavailableReason: idle, Id: "pane.move", Variant: "window");
        yield return new("Swap pane with the next one", "", () =>
        {
            swap();
            return Task.CompletedTask;
        }, Category: PaletteCategory.Pane,
            UnavailableReason: paneCount < 2 ? CommandAvailability.OnlyOnePane : null, Id: "pane.swap.next");
    }

    internal static IEnumerable<WorkspaceCommand> FontSizes(Action<int> setSize)
    {
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
            yield return new($"Text size {size}", "", () =>
            {
                setSize(size);
                return Task.CompletedTask;
            }, "font size", PaletteCategory.Terminal, Id: "font.set", Variant: size.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    internal static IEnumerable<WorkspaceCommand> TextSizeActions(int currentSize, string target,
        Func<TerminalTextSizeAction, Task> apply)
    {
        yield return TextSizeAction("Increase terminal text size", "larger bigger zoom in",
            TerminalTextSizeAction.Increase, "increase", currentSize, target, apply);
        yield return TextSizeAction("Decrease terminal text size", "smaller zoom out",
            TerminalTextSizeAction.Decrease, "decrease", currentSize, target, apply);
        yield return TextSizeAction("Reset terminal text size", "default normal zoom",
            TerminalTextSizeAction.Reset, "reset", currentSize, target, apply);
    }

    private static WorkspaceCommand TextSizeAction(string title, string aliases, TerminalTextSizeAction action,
        string variant, int currentSize, string target, Func<TerminalTextSizeAction, Task> apply) =>
        new(title, "", () => apply(action), $"font size text {aliases}", PaletteCategory.Terminal,
            $"{target} · {currentSize}", Id: WorkspaceActionIds.TextSize, Variant: variant);
}
