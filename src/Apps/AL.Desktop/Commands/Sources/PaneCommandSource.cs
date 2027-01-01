namespace AL.Desktop;

/// <summary>What the commands of the panes run.</summary>
internal sealed record PaneActions
{
    internal required Func<Guid, Guid, Task> MoveToBackground { get; init; }
    internal required Func<WorkspaceNode?> VisibleTree { get; init; }
    internal required Func<WorkspaceNode?, Guid, Task> Focus { get; init; }
    internal required Func<WorkspaceLayout, Guid, PaneDirection, Task> Resize { get; init; }
    internal required Func<WorkspaceLayout, Guid, Task> Zoom { get; init; }
    internal required Func<WorkspaceLayout, Guid, Task> Equalize { get; init; }
    internal required Func<IPaneHandle?> Handle { get; init; }
    internal required Func<Guid, IReadOnlyList<PaneScreenChoice>> OtherScreens { get; init; }
    internal required Func<WorkspaceAxis, Task> Split { get; init; }
    internal required Action<Guid> SwapWithNext { get; init; }

    /// <summary>What Close pane closes now: the active page, or else the active pane.</summary>
    internal required Func<WorkspaceCloseTarget> CloseTarget { get; init; }

    internal required Func<WorkspaceCloseTarget, Func<bool>, Task> Close { get; init; }
    internal required Func<string> CloseShortcut { get; init; }
}

/// <summary>Splitting, moving between, arranging and closing panes.</summary>
internal sealed class PaneCommandSource(PaneActions actions)
{
    internal IEnumerable<WorkspaceCommand> Background(CommandContext context)
    {
        var (screen, pane) = (context.ScreenId, context.PaneId);
        yield return new WorkspaceCommand("Move to background", "", () => actions.MoveToBackground(screen, pane),
                "detach keep running close pane", PaletteCategory.Pane, context.PaneLabel,
                context.State.Screen ?? context.Idle ?? context.State.Host, WorkspaceActionIds.MoveToBackground, pane)
            .When(context.SameScreen);
    }

    internal IEnumerable<WorkspaceCommand> Layout(CommandContext context)
    {
        var (pane, layout) = (context.PaneId, context.Layout);
        var visible = actions.VisibleTree();
        foreach (var action in PanePalette.Navigation(pane, layout, visible,
            destination => actions.Focus(visible, destination),
            direction => layout is null ? Task.CompletedTask : actions.Resize(layout, pane, direction),
            () => layout is null ? Task.CompletedTask : actions.Zoom(layout, pane),
            () => layout is null ? Task.CompletedTask : actions.Equalize(layout, pane)))
            yield return OnScreen(action with { Target = context.PaneLabel }, context);
        var handle = actions.Handle();
        foreach (var action in PanePalette.Layout(layout?.Panes.Count ?? 0,
            handle is { MovesToScreens: true } ? actions.OtherScreens(pane) : [],
            handle?.Controller.Current is { Exited: false }, actions.Split,
            destination => handle is null ? Task.CompletedTask : handle.MoveAsync(destination),
            () => actions.SwapWithNext(pane)))
            yield return OnScreen(action with { TargetId = pane, Target = context.PaneLabel }, context);
    }

    private static WorkspaceCommand OnScreen(WorkspaceCommand command, CommandContext context) =>
        command.Blocked(context.State.Screen).When(context.SameScreen);

    internal IEnumerable<WorkspaceCommand> Close(CommandContext context)
    {
        var close = actions.CloseTarget();
        var current = context.Current;
        var command = close.Command(() => actions.Close(close, current), actions.CloseShortcut());
        if (command is not null)
            yield return close.Screen is Guid screen && close.Tool is null
                ? command with
                {
                    TargetId = screen,
                    Target = context.PaneLabel.Length > 0 ? context.PaneLabel : context.ScreenLabel
                }
                : command;
        if (command is not { Id: WorkspaceActionIds.PaneClose })
            yield return new("Close pane", "", () => Task.CompletedTask, "detach panel", PaletteCategory.Pane,
                UnavailableReason: context.State.Screen ?? CommandAvailability.NoTerminal,
                Id: WorkspaceActionIds.PaneClose);
    }
}
