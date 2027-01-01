using AL.Desktop;
using AL.Session.Client;
using static SubstituteWindow;

/// <summary>Closing when a terminal exits, the connection is lost or there is no host.</summary>
internal static class CloseRuleHostViewChecks
{
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(600);

    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            HostOffline();
            ExitDuringTheClose();
            ExitByItself();
            ConnectionLostDuringTheClose();
            AnotherScreenTakesThePlace();
        });
        Console.WriteLine("PASS close rule: exits, a lost connection and a missing host leave the right panes");
    }

    // Without the host the view closes and nothing ends, whatever the terminal does.
    private static void HostOffline()
    {
        foreach (var wholeScreen in (bool[])[false, true])
        {
            using var open = new SubstituteWindow();
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            // As when the host is lost: the connection and the terminal go in one step. A resize that is still queued
            // would otherwise look for the host and say that there is none.
            var shown = ConnectedFixture.Active(open.Window);
            StatusBarChecks.Detach(open.Window);
            Invoke(shown, "ResetAttachment");
            var said = open.Window.Notices.History.Count;
            var close = wholeScreen ? open.Window.CloseScreenAsync(screen) : open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Screens == 0 && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "Without the host a pane could not be closed, or ended.");
            Require(open.Window.Notices.History.Count == said + 1 && open.Window.Notices.Current is
                { Severity: NoticeSeverity.Warning } notice && notice.Text.StartsWith("The session host is offline"),
                "Closing without the host did not say in one warning that nothing was ended: " +
                string.Join(" | ", open.Window.Notices.History.Select(entry => $"{entry.Severity} {entry.Text}")));
        }
    }

    // Ending a terminal wakes the read of its pane, which reports an exit while the close still works on that pane.
    private static void ExitDuringTheClose()
    {
        foreach (var readFirst in (bool[])[true, false])
        foreach (var count in (int[])[1, 2])
        {
            using var open = new SubstituteWindow();
            var first = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(first);
            var closed = first;
            if (count == 2)
            {
                closed = open.Terminals.Add(idle: true);
                pane = open.Split(screen, closed);
            }
            if (readFirst) open.Terminals.CloseReplyDelay = Slow;
            else open.Terminals.ListDelayAfterEnd = Slow;
            var close = open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Settle();
            Require(close.Result && !open.Terminals.Running(closed.Id) &&
                (count == 1 || open.Terminals.Running(first.Id)) && open.Screens == count - 1 &&
                !open.Window.Notices.History.Any(notice => notice.Severity >= NoticeSeverity.Warning),
                $"The exit of a terminal disturbed its close: {count} panes, {open.Window.Notices.Current?.Text}");
            Guid[] kept = count == 1 ? [] : [first.Id];
            Require(open.Saved().SequenceEqual(kept), $"The saved layout is wrong after closing one of {count} panes.");
        }
    }

    private static void ExitByItself()
    {
        // Either the output or the list of terminals tells of the exit first.
        foreach (var listFirst in new[] { false, true })
        {
            using var open = new SubstituteWindow();
            open.Terminals.ListTellsFirst = listFirst;
            var last = open.Terminals.Add(idle: true);
            var first = open.Terminals.Add(idle: true);
            open.Show(last);
            open.Show(first);
            open.Terminals.Exit(first.Id);
            open.Until(() => open.Screens == 1 && ConnectedFixture.Active(open.Window).Current?.Id == last.Id,
                $"No other screen took the place of the exited one (list first: {listFirst}).");
            open.Terminals.Exit(last.Id);
            open.Until(() => open.Screens == 0, "The screen of an exited terminal stayed.");
            Settle();
            Require(open.Saved().Count == 0, "The saved session kept the screen of a terminal that exited.");
        }
    }

    private static void ConnectionLostDuringTheClose()
    {
        using var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        open.Terminals.DropsOnEnd = true;
        UiFailureReporter.Ledger.Expect("Session connection", typeof(SessionConnectionException));
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(!close.Result && open.Screens == 1 && open.Terminals.Running(terminal.Id) &&
            open.Said("could not be ended, so its pane stays."), "A lost connection removed the pane.");
    }

    // The end of the terminal alone takes its screen away, before the close removes it.
    private static void AnotherScreenTakesThePlace()
    {
        foreach (var explicitly in new[] { false, true })
        {
            using var open = new SubstituteWindow();
            var stays = open.Terminals.Add(idle: false);
            var ends = open.Terminals.Add(idle: true);
            open.Show(stays);
            var (screen, pane) = open.Show(ends);
            Require(open.Screens == 2, "The fixture has no second screen.");
            if (explicitly)
            {
                var end = open.Question(() => (Task<bool>)Invoke(open.Window, "EndActiveTerminalAsync")!, "End terminal?");
                open.Answer("End terminal");
                open.Finish(end);
            }
            else open.Finish(open.Window.ClosePaneAsync(screen, pane));
            Require(!open.Terminals.Running(ends.Id) && open.Screens == 1 &&
                ConnectedFixture.Active(open.Window).Current is { CanWrite: true } current && current.Id == stays.Id,
                $"No other screen took the place of the closed one (End terminal: {explicitly}).");
        }
    }
}
