namespace AL.Desktop;

internal static class PanePalette
{
    internal static IEnumerable<WorkspaceCommand> Navigation(Guid paneId, WorkspaceLayout layout,
        Func<PaneDirection, Task> focus, Func<PaneDirection, Task> resize, Func<Task> zoom, Func<Task> equalize)
    {
        foreach (var direction in Enum.GetValues<PaneDirection>())
        {
            var neighbor = layout.DirectionalNeighbor(paneId, direction);
            var variant = direction.ToString().ToLowerInvariant();
            yield return new($"Focus {variant}", "", () => focus(direction),
                "pane panel", PaletteCategory.Pane, TargetId: paneId,
                UnavailableReason: neighbor is null ? $"No pane to the {variant}." : null,
                Id: WorkspaceActionIds.PaneFocus, Variant: variant);
        }
        foreach (var direction in Enum.GetValues<PaneDirection>())
        {
            var variant = direction.ToString().ToLowerInvariant();
            yield return new($"Resize pane {variant}", "", () => resize(direction), "pane panel divider",
                PaletteCategory.Pane, TargetId: paneId,
                UnavailableReason: layout.TryResizeToward(paneId, direction, 1, out _) ? null : "No split to resize.",
                Id: WorkspaceActionIds.PaneResize, Variant: variant);
        }
        yield return new("Zoom pane / restore", "", zoom, "maximize pane", PaletteCategory.Pane,
            TargetId: paneId, Id: WorkspaceActionIds.PaneZoom);
        yield return new("Equalize splits to 50/50", "", equalize, "balance panes", PaletteCategory.Pane,
            TargetId: paneId, UnavailableReason: !HasSplit(layout.Root) ? "Split this screen first." : null,
            Id: WorkspaceActionIds.PaneEqualize);
    }

    private static bool HasSplit(WorkspaceNode node) => node is WorkspaceSplit;

    internal static IEnumerable<WorkspaceCommand> Layout(int paneCount, IReadOnlyList<PaneScreenChoice> screens,
        bool running, Func<WorkspaceAxis, Task> split, Func<PaneDestination, Task> move, Func<Task> showCopy,
        Action swap)
    {
        yield return new("Split right", "", () => split(WorkspaceAxis.Horizontal),
            "split pane horizontal", PaletteCategory.Pane, Id: WorkspaceActionIds.PaneSplitRight);
        yield return new("Split down", "", () => split(WorkspaceAxis.Vertical),
            "split pane vertical", PaletteCategory.Pane, Id: WorkspaceActionIds.PaneSplitDown);
        if (running)
        {
            foreach (var screen in screens)
                yield return new($"Move active pane to {screen.Title}", "",
                    () => move(new(screen.Screen, InNewWindow: false)), Category: PaletteCategory.Pane,
                    UnavailableReason: screen.Full ? "No room" : null,
                    Id: "pane.move", Variant: screen.Screen.ToString("N"));
            if (paneCount > 1)
                yield return new("Move active pane to new screen", "", () => move(PaneDestination.NewScreen),
                    Category: PaletteCategory.Pane, Id: "pane.move", Variant: "screen");
            yield return new("Move active pane to new window", "", () => move(PaneDestination.NewWindow),
                Category: PaletteCategory.Pane, Id: "pane.move", Variant: "window");
            yield return new("Show read-only copy below", "", showCopy, "observe terminal", PaletteCategory.Pane,
                UnavailableReason: paneCount >= WorkspaceLayout.MaximumPanes ? "No room" : null,
                Id: "pane.copy.below");
        }
        yield return new("Swap active pane with next", "", () =>
        {
            swap();
            return Task.CompletedTask;
        }, Category: PaletteCategory.Pane, UnavailableReason: paneCount < 2 ? "Split this screen first." : null,
            Id: "pane.swap.next");
    }

    internal static IEnumerable<WorkspaceCommand> FontSizes(Action<int> setSize)
    {
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
            yield return new($"Font size · {size} DIP", "", () =>
            {
                setSize(size);
                return Task.CompletedTask;
            }, Category: PaletteCategory.Pane, Id: "font.set", Variant: size.ToString(System.Globalization.CultureInfo.InvariantCulture));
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
            $"{target} · {currentSize} DIP", Id: WorkspaceActionIds.TextSize, Variant: variant);
}
