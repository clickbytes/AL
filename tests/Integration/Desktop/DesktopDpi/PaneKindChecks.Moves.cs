using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;

// The pane that a screen opened with moves like any other, with its program running and its writer.
internal static partial class PaneKindChecks
{
    private static void MovesThePaneThatOpenedAScreen()
    {
        foreach (var alone in (bool[])[false, true])
        {
            MovesItToAnotherScreen(alone);
            MovesItToANewWindow(alone);
        }
        MovesItToANewScreen();
    }

    // The first pane of its screen, selected, alone or with a second pane beside it.
    private static (Guid Terminal, Guid Pane) OpenPane(PaneHost shared, PaneWindow open, bool alone)
    {
        var terminal = shared.Terminals.Add(false);
        open.Select(terminal);
        var pane = open.PaneOf(terminal.Id);
        if (!alone)
        {
            open.Split();
            open.Activate(pane);
            open.Until(() => open.Shows(terminal.Id) && open.Active.CanWrite, "The first pane was not selected.");
        }
        open.Describe(pane, terminal.Id);
        return (terminal.Id, pane);
    }

    private static void MovesItToAnotherScreen(bool alone)
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var other = shared.Terminals.Add(false);
        open.Select(other);
        var destination = open.ScreenOf(other.Id);
        var (terminal, pane) = OpenPane(shared, open, alone);
        open.Do(open.ActiveHandle().MoveAsync(new(destination, InNewWindow: false)));
        open.Until(() => open.Displayed == destination && open.Panes(destination) == 2 && open.Shows(terminal) &&
            open.Active.CanWrite, "The first pane did not join the other screen with its writer.");
        Require(open.Screens == (alone ? 1 : 2) && open.PaneOf(terminal) == pane && shared.Terminals.Running(terminal),
            "The move changed more than the screen of the pane.");
        open.RequireDescribed(terminal);
    }

    private static void MovesItToANewScreen()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var (terminal, pane) = OpenPane(shared, open, alone: false);
        var home = open.ScreenOf(terminal);
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        open.Until(() => open.Screens == 2 && open.Displayed == open.ScreenOf(terminal) && open.Shows(terminal) &&
            open.Active.CanWrite, "The first pane did not get a screen of its own with its writer.");
        var screen = open.ScreenOf(terminal);
        Require(screen != home && open.Panes(home) == 1 && open.PaneOf(terminal) == pane &&
            shared.Terminals.Running(terminal), "The move to a new screen changed more than the screen of the pane.");
        open.RequireDescribed(terminal);
        // The only pane of a screen has a screen of its own already, so nothing changes.
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        Require(open.Screens == 2 && open.ScreenOf(terminal) == screen && open.Active.CanWrite,
            "Moving the only pane of a screen to a new screen changed something.");
    }

    private static void MovesItToANewWindow(bool alone)
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var (terminal, _) = OpenPane(shared, open, alone);
        TerminalWindow? opened = null;
        using var watch = Window.WindowOpenedEvent.AddClassHandler<TerminalWindow>((window, _) => opened = window);
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewWindow));
        Require(opened is not null, "Moving a pane to a new window opened none.");
        using var other = new PaneWindow(shared, opened!);
        other.Until(() => other.Screens == 1 && other.Shows(terminal) && other.Active.CanWrite,
            "The other window does not control the moved terminal.");
        Require(open.Screens == (alone ? 0 : 1) && shared.Terminals.Running(terminal) && !open.Saves(terminal),
            "The window that the pane left still has it.");
        other.RequireDescribed(terminal);
    }

    // A busy pane cannot leave its terminal. The move waits for it, and is undone when that takes too long.
    private static void MovesABusyPaneToANewWindow()
    {
        foreach (var freed in (bool[])[true, false])
        {
            using var shared = new PaneHost();
            using var open = new PaneWindow(shared);
            var (terminal, pane) = OpenPane(shared, open, alone: true);
            var busy = open.View(terminal).Controller.DetachAsync(PaneHost.Held);
            TerminalWindow? opened = null;
            var closed = false;
            using var watch = Window.WindowOpenedEvent.AddClassHandler<TerminalWindow>((window, _) =>
            {
                opened = window;
                window.Closed += (_, _) => closed = true;
            });
            var move = open.ActiveHandle().MoveAsync(PaneDestination.NewWindow);
            open.Until(() => opened is not null, "A move to a new window opened none.");
            if (freed) shared.Release.SetResult();
            open.Do(move);
            if (freed)
            {
                using var other = new PaneWindow(shared, opened!);
                other.Until(() => other.Shows(terminal) && other.Active.CanWrite,
                    "The move did not wait for the busy pane.");
                Require(open.Screens == 0, "The moved terminal stayed in its window as well.");
            }
            else
            {
                open.Until(() => closed, "The window of a move that did not happen stayed open.");
                Require(open.Screens == 1 && open.PaneOf(terminal) == pane && open.Writes(terminal) &&
                    open.Window.Notices.History.Any(notice => notice.Text.Contains("stays in this window",
                        StringComparison.Ordinal)), "A move that did not happen was not said.");
                shared.Release.SetResult();
            }
            open.Do(busy);
        }
    }
}
