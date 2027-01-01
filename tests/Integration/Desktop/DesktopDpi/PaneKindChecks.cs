using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Threading;
using static SubstituteSessionHost;

// What a person sees of screens and panes, whichever pane of a screen it is. The checks drive a window through what a
// person does, against a substitute host, so they do not depend on how the window holds its panes.
internal static partial class PaneKindChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            SelectsBetweenThreeScreens();
            ClosesTheLeftPaneOfASplit();
            KeepsAPaneWhoseProgramFailed();
            ClosesAPaneWhoseProgramEnded();
            MovesTheSecondPane();
            MovesThePaneThatOpenedAScreen();
            MovesABusyPaneToANewWindow();
            StartsANewScreenAtTheSizeOfItsPane();
            RestoresAScreenIntoAWindow();
            RegainsALostHost();
            SharesATerminalBetweenTwoWindows();
            ShowsHomeWithoutAScreen();
        });
        Console.WriteLine("PASS panes select, close, end, move, restore, reconnect, share a terminal and leave Home");
    }

    private static void SelectsBetweenThreeScreens()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var terminals = new[] { shared.Terminals.Add(true), shared.Terminals.Add(true), shared.Terminals.Add(true) };
        foreach (var terminal in terminals) open.Select(terminal);
        Require(open.Screens == 3, "Three terminals did not get three screens.");
        foreach (var terminal in new[] { terminals[0], terminals[1], terminals[2], terminals[0] })
        {
            open.Select(terminal);
            Require(open.Displayed == open.ScreenOf(terminal.Id), "Selecting a terminal did not show its screen.");
            open.Until(() => open.Surface.IsFocused, "The selected terminal did not get the keyboard.");
        }
        open.Do(open.Invoke("SelectViewAsync", (Guid?)open.ScreenOf(terminals[1].Id)));
        open.Until(() => open.Shows(terminals[1].Id) && open.Active.CanWrite, "Selecting a screen tab did not show it.");
        Require(open.Screens == 3, "Selecting changed the number of screens.");
    }

    private static void ClosesTheLeftPaneOfASplit()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var firstPane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Do(open.Window.ClosePaneAsync(screen, firstPane));
        open.Until(() => open.Shows(second) && open.Active.CanWrite, "The other pane was not selected after a close.");
        Require(open.Screens == 1 && open.Panes(screen) == 1, "Closing the first pane did not leave the other alone.");
        open.Until(() => open.Surface.IsFocused, "The remaining pane did not get the keyboard.");
        Require(!shared.Terminals.Running(first.Id) && shared.Terminals.Running(second),
            "Closing the first pane ended the wrong terminal.");
    }

    private static void KeepsAPaneWhoseProgramFailed()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var pane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Activate(pane);
        open.Until(() => open.Shows(first.Id), "The first pane was not selected.");
        shared.Terminals.Exit(first.Id, 3);
        open.Until(() => open.Ended(pane)?.Contains("code 3", StringComparison.Ordinal) == true,
            "A program that failed did not leave its pane with the reason.");
        Require(open.Screens == 1 && open.Panes(screen) == 2 && shared.Terminals.Running(second),
            "A failed program took more than its own terminal.");
    }

    private static void ClosesAPaneWhoseProgramEnded()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var pane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Activate(pane);
        open.Until(() => open.Shows(first.Id), "The first pane was not selected.");
        shared.Terminals.Exit(first.Id);
        open.Until(() => open.Screens == 1 && open.Panes(screen) == 1 && open.Shows(second),
            "A program that ended well did not close its pane.");
    }

    private static void MovesTheSecondPane()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(false);
        var third = shared.Terminals.Add(false);
        open.Select(third);
        var other = open.ScreenOf(third.Id);
        open.Select(first);
        var home = open.ScreenOf(first.Id);
        var second = open.Split();
        open.Do(open.ActiveHandle().MoveAsync(new(other, InNewWindow: false)));
        open.Until(() => open.Screens == 2 && open.Displayed == other && open.Panes(other) == 2 && open.Shows(second) &&
            open.Active.CanWrite, "The pane did not join the other screen with its writer.");
        Require(open.Panes(home) == 1 && open.ScreenOf(first.Id) == home, "The source screen lost its other pane.");
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        open.Until(() => open.Screens == 3 && open.Displayed == open.ScreenOf(second) && open.Shows(second),
            "The moved pane did not get a screen of its own.");
        Require(shared.Terminals.Running(first.Id) && shared.Terminals.Running(second) &&
            shared.Terminals.Running(third.Id), "A move ended a terminal.");
    }

    private static void RestoresAScreenIntoAWindow()
    {
        using var shared = new PaneHost();
        var first = shared.Terminals.Add(true);
        WorkspaceTabSnapshot tab;
        Guid second;
        using (var source = new PaneWindow(shared))
        {
            source.Select(first);
            second = source.Split();
            tab = source.Window.CaptureMainWindow()!.Tabs.Single();
        }
        using var open = new PaneWindow(shared);
        open.Restore(tab);
        open.Until(() => open.Screens == 1 && open.Shows(second) && open.Active.CanWrite,
            "A restored screen did not select and control its saved pane.");
        var restored = open.Window.CaptureMainWindow()!.Tabs.Single().Root.EnumeratePanes()
            .Select(pane => pane.Session!.SessionId).ToHashSet();
        Require(restored.SetEquals([first.Id, second]), "A restored screen does not save the same terminals.");
        open.Activate(open.PaneOf(first.Id));
        open.Until(() => open.Shows(first.Id), "The first restored pane could not be selected.");
    }

    private static void RegainsALostHost()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        var third = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        open.Select(third);
        open.Lose();
        foreach (var terminal in new[] { third.Id, first.Id, second })
        {
            open.Do(open.Window.Controller.RefreshListAsync());
            // A selection is ignored while the window still reconnects.
            open.Until(() => open.Window.Controller is { Connected: true, Busy: false },
                "The window did not reconnect to the host.");
            open.Do(open.Invoke("SelectAsync", (Guid?)terminal));
            open.Activate(open.PaneOf(terminal));
            open.Until(() => open.Shows(terminal) && open.Active.CanWrite,
                "A terminal did not come back after the host was lost.");
        }
        Require(open.Screens == 2, "Losing the host changed the screens.");
    }

    private static void SharesATerminalBetweenTwoWindows()
    {
        using var shared = new PaneHost();
        using var left = new PaneWindow(shared);
        var terminal = shared.Terminals.Add(true);
        left.Select(terminal);
        using var right = new PaneWindow(shared);
        right.Do(right.Window.Controller.RefreshListAsync());
        right.Do(right.Invoke("SelectAsync", (Guid?)terminal.Id));
        right.Until(() => right.Shows(terminal.Id) && !right.Active.CanWrite,
            "The second window did not show the terminal read-only.");
        Require(left.Active.CanWrite, "Showing a terminal elsewhere took its writer.");
        right.Do(right.Invoke("TakeAsync"));
        right.Until(() => right.Active.CanWrite, "Take control did not give the writer.");
        left.Until(() => !left.Active.CanWrite, "The first window still writes after another took control.");
    }

    private static void StartsANewScreenAtTheSizeOfItsPane()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        open.Do(open.Invoke("NewScreenAsync", "cmd", null));
        open.Until(() => open.Screens == 1 && open.Active.CanWrite && open.Surface.Bounds.Width > 0,
            "A window without a screen did not open one.");
        Require(shared.StartedSize == open.Surface.GridSize,
            $"A terminal started at {shared.StartedSize} and its pane holds {open.Surface.GridSize}.");
    }

    private static void ShowsHomeWithoutAScreen()
    {
        using var shared = new PaneHost();
        var terminal = shared.Terminals.Add(true);
        using var open = new PaneWindow(shared);
        open.Window.ShowsHomeWithoutScreen = true;
        open.Invoke("QueueHome");
        open.Until(() => open.Page == WorkspaceToolHost.HomePage, "A window without a screen did not show Home.");
        open.Select(terminal);
        open.Until(() => open.Page is null, "Home stayed over the first screen.");
        open.Do(open.Window.ClosePaneAsync(open.ScreenOf(terminal.Id), open.PaneOf(terminal.Id)));
        open.Until(() => open.Screens == 0 && open.Page == WorkspaceToolHost.HomePage,
            "Closing the last pane did not lead to Home.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
