using AL.Desktop;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AL.Session.Client;
using static SubstituteWindow;

/// <summary>A terminal that another pane, window or saved session holds stays.</summary>
internal static class CloseRuleSharedViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            PanesThatNeverEnd();
            HeldBySavedSession();
            WhereATerminalIs();
        });
        Console.WriteLine("PASS close rule: a terminal that is held elsewhere keeps running and counts where it is");
    }

    private static void PanesThatNeverEnd()
    {
        // Read-only here, because another window controls it.
        using (var open = new SubstituteWindow())
        {
            var terminal = open.Terminals.Add(idle: true);
            open.Terminals.GiveToAnotherWindow(terminal.Id);
            var (screen, pane) = open.Show(terminal);
            var close = open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id) && open.Screens == 0 &&
                open.Said("is read-only here, so it keeps running."), "A read-only pane ended its terminal.");
        }

        // The same terminal in two panes.
        using (var open = new SubstituteWindow())
        {
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            var copy = open.Split(screen, terminal);
            var close = open.Window.ClosePaneAsync(screen, copy);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "A pane ended a terminal that another pane shows.");
            Require(open.Saved().SequenceEqual([terminal.Id]), "The remaining pane is missing from the saved layout.");
        }

        // Shown in another window.
        using (var open = new SubstituteWindow())
        {
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            open.Window.OpenTerminalWindows = () => [new OtherWindow(terminal.Id)];
            var close = open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "A pane ended a terminal that another window shows.");
        }
    }

    // A session whose window is closed still has its panes, so its terminals live.
    private static void HeldBySavedSession()
    {
        using var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: true);
        using (var other = new SubstituteWindow(open))
        {
            other.Show(terminal);
            Require(other.Saved().SequenceEqual([terminal.Id]), "The other session did not save its pane.");
        }
        // With the writer lease still taken, the terminal would be kept as read-only, whatever was saved.
        open.Terminals.ReleaseWriter(terminal.Id);
        var (screen, _) = open.Show(terminal);
        Require(ConnectedFixture.Active(open.Window).Current is { CanWrite: true }, "The window does not control the terminal.");
        var close = open.Window.CloseScreenAsync(screen);
        open.Finish(close);
        Require(close.Result && !open.Asking && open.Screens == 0 && open.Terminals.Running(terminal.Id) &&
            !open.Terminals.AskedToEnd(terminal.Id), "A terminal that a saved session holds was ended.");
    }

    // One answer for the status bar and the Explorer rows.
    private static void WhereATerminalIs()
    {
        using var open = new SubstituteWindow();
        var background = open.Terminals.Add(idle: false);
        var saved = open.Terminals.Add(idle: false);
        var window = open.Terminals.Add(idle: false);
        var screen = open.Terminals.Add(idle: false);
        var current = open.Terminals.Add(idle: false);
        // This window has read the saved sessions before the other one saves its own.
        open.Wait(open.Window.Controller.RefreshListAsync());
        open.Until(() => open.Count == "5 in background", $"The status bar does not count all: {open.Count}");
        Settle();
        using (var other = new SubstituteWindow(open))
        {
            other.Show(saved);
            other.Saved();
        }
        open.Window.OpenTerminalWindows = () => [new OtherWindow(window.Id)];
        open.Show(screen);
        open.Show(current);
        open.Until(() => open.Count == "1 in background", $"The status bar disagrees: {open.Count}");
    }
}
