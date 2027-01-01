namespace AL.Desktop;

/// <summary>What the commands of the screens run.</summary>
internal sealed record ScreenActions
{
    /// <summary>Why no screen can be opened now, or null when one can.</summary>
    internal required Func<string?> OpeningBlocker { get; init; }

    internal required Func<Task> Open { get; init; }
    internal required Action<string> Refuse { get; init; }
    internal required Func<string, string> ShellName { get; init; }
    internal required Func<Guid, Guid?, Task> Rename { get; init; }
    internal required string RecoverTitle { get; init; }
    internal required Func<Guid, bool> CanRecover { get; init; }
    internal required Func<Guid, Task> Recover { get; init; }
    internal required Func<Guid, Task> Close { get; init; }
    internal required Func<string?> ReopenBlocker { get; init; }
    internal required Func<Task> Reopen { get; init; }

    /// <summary>The commands of the screens that are shown beside each other.</summary>
    internal required Func<IEnumerable<WorkspaceCommand>> Views { get; init; }
}

/// <summary>Opening, naming, closing and arranging screens.</summary>
internal sealed class ScreenCommandSource(ScreenActions actions)
{
    internal IEnumerable<WorkspaceCommand> New(CommandContext context)
    {
        var shell = context.PreferredShell is { } preferred ? actions.ShellName(preferred) : "";
        yield return new("New screen", "", Open, $"new tab {shell}".Trim(), PaletteCategory.Screen,
            context.SessionLabel,
            actions.OpeningBlocker() is { } blocker ? context.State.Host ?? blocker : null,
            WorkspaceActionIds.NewScreen, context.SessionId);
    }

    // The host can be gone by the time the command runs.
    private Task Open()
    {
        if (actions.OpeningBlocker() is not { } reason) return actions.Open();
        actions.Refuse(reason);
        return Task.CompletedTask;
    }

    /// <summary>Naming the screen and its pane, and starting the terminals of the screen that ended.</summary>
    internal IEnumerable<WorkspaceCommand> Selected(CommandContext context)
    {
        var state = context.State;
        foreach (var action in context.Selection.Screen(context.ScreenId, context.PaneId, actions.Rename,
            actions.RecoverTitle, actions.Recover, context.ScreenLabel, context.PaneLabel))
            yield return action.Blocked(state.HasTerminal ? null : CommandAvailability.NoTerminal)
                .Blocked(action.Id == "screen.recover" && state.HasTerminal && !actions.CanRecover(context.ScreenId)
                    ? state.Terminal ?? "No ended terminal to start" : null);
    }

    internal IEnumerable<WorkspaceCommand> Close(CommandContext context)
    {
        var screen = context.ScreenId;
        yield return new WorkspaceCommand("Close screen", "", () => actions.Close(screen), "close tab detach",
                PaletteCategory.Screen, context.ScreenLabel, context.State.Screen, "screen.close", screen)
            .When(context.SameScreen);
    }

    internal IEnumerable<WorkspaceCommand> Reopen(CommandContext context)
    {
        yield return new("Reopen closed screen", "", actions.Reopen, "undo close tab restore", PaletteCategory.Screen,
            UnavailableReason: actions.ReopenBlocker(), Id: "screen.reopen");
    }

    internal IEnumerable<WorkspaceCommand> Arrangement(CommandContext context)
    {
        foreach (var action in actions.Views())
        {
            var screenAction = action.Category == PaletteCategory.App
                ? action with { Category = PaletteCategory.Screen, Target = context.ScreenLabel }
                : action;
            yield return screenAction.When(context.Current);
        }
    }
}
