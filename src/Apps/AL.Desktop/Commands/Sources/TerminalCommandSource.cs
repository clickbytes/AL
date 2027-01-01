namespace AL.Desktop;

/// <summary>What the commands run on the terminal that is shown.</summary>
internal sealed record TerminalViewActions
{
    /// <summary>The control of the active terminal.</summary>
    internal required Func<TerminalView> View { get; init; }

    internal required Func<SessionController> Owner { get; init; }
    internal required Func<bool> ToolPage { get; init; }
    internal required Action<string> Refuse { get; init; }
    internal required Action<TerminalView, string> Find { get; init; }
    internal required Func<TerminalView, Task> FindLocations { get; init; }
    internal required Func<Task> Archive { get; init; }
    internal required Func<Task> ViewArchive { get; init; }
    internal required Func<Task> DeleteArchive { get; init; }
    internal required Func<Guid, Guid, string> PaneLabel { get; init; }
    internal required Func<Guid?> ActiveView { get; init; }
    internal required Func<Guid?> Screen { get; init; }
    internal required Action<TerminalTextSizeAction> ApplyTextSize { get; init; }
    internal required Func<bool> HasFontSizes { get; init; }
    internal required Action<Guid, int> SetFontSize { get; init; }
}

/// <summary>What the commands run on the terminals of the session host.</summary>
internal sealed record TerminalHostActions
{
    internal required Func<int> InBackground { get; init; }
    internal required Func<Task> EndInBackground { get; init; }
    internal required Func<bool> CanTakeControl { get; init; }
    internal required Func<Task> TakeControl { get; init; }
    internal required Func<Guid> Generation { get; init; }
    internal required Func<OverviewTarget, Func<bool>, Task> Preview { get; init; }
    internal required Func<Guid, Task> Select { get; init; }
    internal required Func<string, Task> Launch { get; init; }
    internal required Func<bool> CanLaunch { get; init; }
    internal required Func<IReadOnlyList<string>> OfferedShells { get; init; }
    internal required Func<string, string> ShellChoiceName { get; init; }
    internal required Func<bool> ToolPage { get; init; }
    internal required Func<Guid?, string?> EndBlocker { get; init; }
}

/// <summary>The text of a terminal, and the terminals that run.</summary>
internal sealed class TerminalCommandSource(TerminalViewActions shown, TerminalHostActions running)
{
    internal IEnumerable<WorkspaceCommand> Text(CommandContext context)
    {
        var view = shown.View();
        var owner = shown.Owner();
        var unavailable = context.State.ToolPage ? CommandAvailability.ReturnToTerminal
            : view.SearchFrame is null ? CommandAvailability.NoTerminal : null;

        WorkspaceCommand Action(string id, string title, string aliases, Func<Task> run, string? reason = null) =>
            new(title, "", () =>
            {
                if (context.TargetBlocker() is { } message)
                {
                    shown.Refuse(message);
                    return Task.CompletedTask;
                }
                if (shown.ToolPage() || shown.View() != view || view.SearchFrame is null) return Task.CompletedTask;
                return run();
            }, aliases, PaletteCategory.Terminal, context.TerminalLabel, unavailable ?? reason, id,
                TargetId: context.View);

        // The panel is named as the shortcut and the menu of a pane name it.
        var scope = context.Terminal is { } session
            ? $"{WorkspaceStyle.ProfileLabel(session.Shell)} · {session.ProcessId}" : "Terminal";
        yield return Action(WorkspaceActionIds.Find, "Find in terminal", "search text history",
            CommandSteps.Immediate(() => shown.Find(view, scope)));
        yield return Action("terminal.locations", "Find locations on screen", "links url files paths folders localhost",
            () => shown.FindLocations(view));
        yield return Action("terminal.copy", "Copy selection", "clipboard text",
            view.CopySelectionAsync, view.HasSelection ? null : CommandAvailability.NoSelection);
        yield return Action("terminal.paste", "Paste", "clipboard insert",
            view.RequestPasteAsync, !owner.Connected ? CommandAvailability.HostOffline :
            owner.Busy || context.State.IsBusy ? CommandAvailability.Busy :
            context.Writer is null || !view.CanWrite ? CommandAvailability.ReadOnly : null);
        yield return Action("terminal.selectAll", "Select all text", "select loaded history output",
            CommandSteps.Immediate(view.SelectLoadedText));
        yield return Action("terminal.prompt.previous", "Previous prompt", "jump shell marker",
            () => view.JumpToPromptAsync(previous: true));
        yield return Action("terminal.prompt.next", "Next prompt", "jump shell marker",
            () => view.JumpToPromptAsync(previous: false));
        yield return Action("terminal.bottom", "Scroll to bottom", "end latest output follow",
            CommandSteps.Immediate(view.ScrollToBottom), view.IsScrolledBack ? null : "Already at the bottom");
    }

    internal IEnumerable<WorkspaceCommand> Archives(CommandContext context)
    {
        var owner = shown.Owner();
        var keepBlocked = context.State.Terminal ?? (owner.Frame is not { } frame ? CommandAvailability.NoTerminal
            : owner.ActiveWriter is null ? CommandAvailability.ReadOnly
            : frame.Alternate ? "The program uses the full screen" : null);
        return WorkspacePalette.Archives(() => context.Selection.RunAsync(shown.Archive), keepBlocked,
            shown.ViewArchive, shown.DeleteArchive);
    }

    internal IEnumerable<WorkspaceCommand> TextSize(CommandContext context)
    {
        var control = shown.View();
        var blocked = SizeBlocker(context);
        var label = context.Screen is Guid screen && context.View is { } pane
            ? $"{context.ScreenLabel} / {shown.PaneLabel(screen, pane)}" : context.SessionLabel;
        // The size changes only while the window still shows the terminal that the command names.
        bool Named() => !shown.ToolPage() && context.Current() && shown.ActiveView() == context.View &&
            shown.Screen() == context.Screen && ReferenceEquals(control, shown.View());
        foreach (var action in PanePalette.TextSizeActions(control.TerminalFontSize, label, size =>
            {
                if (Named()) shown.ApplyTextSize(size);
                return Task.CompletedTask;
            }))
            yield return (action with { TargetId = context.View }).Blocked(blocked);
    }

    internal IEnumerable<WorkspaceCommand> FontSizes(CommandContext context)
    {
        if (!shown.HasFontSizes()) yield break;
        foreach (var action in PanePalette.FontSizes(size =>
            {
                if (context.View is { } view && context.Current()) shown.SetFontSize(view, size);
            }))
            yield return (action with { TargetId = context.View })
                .Blocked(SizeBlocker(context) ?? (context.State.IsBusy ? CommandAvailability.Busy : null));
    }

    private static string? SizeBlocker(CommandContext context) =>
        context.State.ToolPage ? CommandAvailability.ReturnToTerminal
        : context.View is null ? CommandAvailability.NoTerminal : null;

    internal IEnumerable<WorkspaceCommand> EndInBackground(CommandContext context)
    {
        yield return new("End all terminals in background…", "", running.EndInBackground, "kill stop background",
            PaletteCategory.Terminal, Id: "background.end",
            UnavailableReason: context.State.Host ??
                (running.InBackground() == 0 ? "No terminals are in background." : null));
    }

    internal IEnumerable<WorkspaceCommand> Control(CommandContext context)
    {
        yield return new("Take control", "",
            () => running.CanTakeControl() ? context.Selection.RunAsync(running.TakeControl) : Task.CompletedTask,
            "claim write writer", PaletteCategory.Terminal, context.TerminalLabel,
            running.CanTakeControl() ? null
                : context.State.Terminal ?? context.Idle ?? "This window already has control", "terminal.take");
        var preview = context.Terminal is { Exited: false } live
            ? new OverviewTarget(running.Generation(), live) : null;
        yield return new("Preview terminal", "",
            () => preview is null ? Task.CompletedTask : running.Preview(preview, context.Current),
            "read only snapshot", PaletteCategory.Terminal, context.TerminalLabel,
            context.State.Screen ?? context.Idle, "terminal.preview");
    }

    /// <summary>Showing a terminal that runs, and a new screen with another shell.</summary>
    internal IEnumerable<WorkspaceCommand> Running(CommandContext context)
    {
        foreach (var action in context.Host.Terminals(context.PreferredShell, running.Select, running.Launch,
            running.CanLaunch, running.OfferedShells(), running.ShellChoiceName))
            yield return action.Blocked(context.State.Host).When(context.SameHost);
    }

    internal IEnumerable<WorkspaceCommand> End(CommandContext context)
    {
        yield return context.Selection.End(() => !running.ToolPage(), context.TerminalLabel,
            context.State.Terminal ?? context.Idle ?? running.EndBlocker(context.View));
    }
}
