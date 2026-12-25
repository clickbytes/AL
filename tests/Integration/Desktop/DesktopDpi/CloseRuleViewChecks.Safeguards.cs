using AL.Desktop;
using AL.Session.Client;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

// The cases in which closing could end, lose or forget a terminal that it must not.
internal static partial class CloseRuleViewChecks
{
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(600);

    private static void Safeguards()
    {
        ExitDuringTheClose();
        ExitByItself();
        HeldBySavedSession();
        OpenedElsewhereDuringTheQuestion();
        ChangedWhileLooking();
        LeaseTakenToAsk();
        MixedScreen();
        BackgroundEndingThroughControls();
        ConnectionLostDuringTheClose();
        AnotherScreenTakesThePlace();
        ShutdownDuringTheNotice();
        WhereATerminalIs();
    }

    // Ending a terminal wakes the read of its pane, which reports an exit while the close still works on that pane.
    private static void ExitDuringTheClose()
    {
        foreach (var readFirst in (bool[])[true, false])
        foreach (var count in (int[])[1, 2])
        {
            using var panes = new Panes(idle: true, count);
            var closed = panes.Sessions[count - 1];
            panes.Activate(count - 1);
            if (readFirst) panes.Terminals.CloseReplyDelay = Slow;
            else panes.Terminals.ListDelayAfterEnd = Slow;
            panes.Click("Close pane");
            panes.Until(() => !panes.Terminals.Running(closed) &&
                (count == 1 ? !panes.Window.IsVisible : panes.Idle && panes.Count == 1),
                $"The pane window did not finish the close: {count} panes, read first {readFirst}.");
            Settle();
            Require(!panes.Window.Notices.History.Any(notice => notice.Severity >= NoticeSeverity.Warning),
                $"A terminal that ended was reported as not ended: {panes.Window.Notices.Current?.Text}");
            if (count == 2)
            {
                Require(panes.Window.IsVisible && panes.Terminals.Running(panes.Sessions[0]),
                    "The pane window closed itself with a live pane in it.");
                Require(panes.CloseAndRead().SequenceEqual([panes.Sessions[0]]),
                    "The pane that stayed is missing from the saved layout.");
            }
            else Require(panes.Read().Count == 0, "The ended pane came back with the saved layout.");
        }

        foreach (var readFirst in (bool[])[true, false])
        {
            using var open = new Open();
            var first = open.Terminals.Add(idle: true);
            var second = open.Terminals.Add(idle: true);
            var (screen, _) = open.Show(first);
            var other = open.Split(screen, second);
            if (readFirst) open.Terminals.CloseReplyDelay = Slow;
            else open.Terminals.ListDelayAfterEnd = Slow;
            var close = open.Window.ClosePaneAsync(screen, other);
            open.Finish(close);
            Settle();
            Require(close.Result && !open.Terminals.Running(second.Id) && open.Terminals.Running(first.Id) &&
                open.Screens == 1 && !open.Window.Notices.History.Any(notice => notice.Severity >= NoticeSeverity.Warning),
                $"The exit of a terminal disturbed its close: {open.Window.Notices.Current?.Text}");
            Require(open.Saved().SequenceEqual([first.Id]), "The saved layout is wrong after closing a split pane.");
        }
    }

    private static void ExitByItself()
    {
        // Either the output or the list of terminals tells of the exit first.
        foreach (var listFirst in new[] { false, true })
        {
            using var open = new Open();
            open.Terminals.ListTellsFirst = listFirst;
            var last = open.Terminals.Add(idle: true);
            var first = open.Terminals.Add(idle: true);
            open.Show(last);
            open.Show(first);
            open.Terminals.Exit(first.Id);
            open.Until(() => open.Screens == 1 && open.Window.Controller.Current?.Id == last.Id,
                $"No other screen took the place of the exited one (list first: {listFirst}).");
            open.Terminals.Exit(last.Id);
            open.Until(() => open.Screens == 0, "The screen of an exited terminal stayed.");
            Settle();
            Require(open.Saved().Count == 0, "The saved session kept the screen of a terminal that exited.");
        }
        using (var panes = new Panes(idle: true, count: 1))
        {
            panes.Terminals.Exit(panes.Sessions[0]);
            panes.Until(() => !panes.Window.IsVisible, "The pane window of an exited terminal stayed.");
            Require(panes.Read().Count == 0, "The saved layout kept the pane of a terminal that exited.");
        }
    }

    // A session whose window is closed still has its panes, so its terminals live.
    private static void HeldBySavedSession()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: true);
        using (var other = new Open(open))
        {
            other.Show(terminal);
            Require(other.Saved().SequenceEqual([terminal.Id]), "The other session did not save its pane.");
        }
        // With the writer lease still taken, the terminal would be kept as read-only, whatever was saved.
        open.Terminals.ReleaseWriter(terminal.Id);
        var (screen, _) = open.Show(terminal);
        Require(open.Window.Controller.Current is { CanWrite: true }, "The window does not control the terminal.");
        var close = open.Window.CloseScreenAsync(screen);
        open.Finish(close);
        Require(close.Result && !open.Asking && open.Screens == 0 && open.Terminals.Running(terminal.Id) &&
            !open.Terminals.AskedToEnd(terminal.Id), "A terminal that a saved session holds was ended.");
    }

    private static void OpenedElsewhereDuringTheQuestion()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Window.OpenTerminalWindows = () => [new OtherWindow(terminal.Id)];
        open.Answer("End terminal");
        open.Finish(close);
        Require(close.Result && open.Screens == 0 && open.Terminals.Running(terminal.Id) &&
            !open.Terminals.AskedToEnd(terminal.Id) && open.Said("is now open elsewhere"),
            "A terminal that another window opened during the question was ended under it.");
    }

    private static void ChangedWhileLooking()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: true);
        var second = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var changed = new TaskCompletionSource();
        open.Terminals.IdleAnswered = changed.Task;
        open.Window.Controller.IdleAnswerLimit = TimeSpan.FromSeconds(20);
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Until(() => open.Terminals.Asked.Any(call => call.Op == "terminal.idle"), "The host was not asked.");
        open.Split(screen, second);
        changed.SetResult();
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id) &&
            open.Said("Something changed"), "A close that was given up said nothing, or ended the terminal.");
    }

    // Asking about a screen that is not current takes its free lease, and Cancel gives it back.
    private static void LeaseTakenToAsk()
    {
        using var open = new Open();
        var first = open.Terminals.Add(idle: false);
        var second = open.Terminals.Add(idle: false);
        open.Wait(open.Window.Controller.RefreshListAsync());
        open.Wait(open.Window.Controller.AttachAsync(first.Id, keepTabs: true));
        var screen = ((WorkspaceTabs)Member(open.Window, "tabs")).FindSession(first.Id)!.ViewId;
        open.Show(second);
        Require(!open.Terminals.HasWriter(first.Id), "The fixture holds the lease that the question has to take.");
        var close = open.Question(() => open.Window.CloseScreenAsync(screen), "Close screen?");
        Require(open.Terminals.HasWriter(first.Id), "The question was asked without the lease.");
        open.Answer("Cancel");
        open.Finish(close);
        Require(!close.Result && open.Screens == 2 && !open.Terminals.HasWriter(first.Id),
            "A cancelled question kept the lease that it took.");
    }

    // A screen with an idle, a busy and a read-only pane: each follows its own rule, with one question.
    private static void MixedScreen()
    {
        foreach (var answer in (string[])["Cancel", "Move to background", "End terminal"])
        {
            using var open = new Open();
            var idle = open.Terminals.Add(idle: true);
            var busy = open.Terminals.Add(idle: false);
            var readOnly = open.Terminals.Add(idle: true);
            open.Terminals.GiveToAnotherWindow(readOnly.Id);
            var (screen, _) = open.Show(idle);
            open.Split(screen, busy);
            open.Split(screen, readOnly);
            var close = open.Question(() => open.Window.CloseScreenAsync(screen), "Close screen?");
            var text = string.Join(' ', open.Dialog.GetVisualDescendants().OfType<TextBlock>().Select(label => label.Text));
            Require(text.Contains("1 terminal on this screen may still be running something"), text);
            open.Answer(answer);
            open.Finish(close);
            var cancelled = answer == "Cancel";
            Require(close.Result != cancelled && !open.Asking && open.Screens == (cancelled ? 1 : 0),
                $"{answer} on a screen left {open.Screens} screens.");
            Require(open.Terminals.Running(idle.Id) == cancelled &&
                open.Terminals.Running(busy.Id) == (answer != "End terminal") && open.Terminals.Running(readOnly.Id) &&
                !open.Terminals.AskedToEnd(readOnly.Id), $"{answer} on a screen ended the wrong terminals.");
        }

        using var partly = new Open();
        var free = partly.Terminals.Add(idle: false);
        var stuck = partly.Terminals.Add(idle: false);
        var (shown, _) = partly.Show(free);
        partly.Split(shown, stuck);
        partly.Terminals.Stuck.Add(stuck.Id);
        var ending = partly.Question(() => partly.Window.CloseScreenAsync(shown), "Close screen?");
        partly.Answer("End terminals");
        partly.Finish(ending);
        Require(!partly.Terminals.Running(free.Id) && partly.Terminals.Running(stuck.Id) && partly.Screens == 1 &&
            partly.Said("could not be ended, so its pane stays."), "One refused end was not kept and said.");
        Require(partly.Saved().SequenceEqual([stuck.Id]), "The pane of the refused end is not what stayed.");
    }

    private static void BackgroundEndingThroughControls()
    {
        using (var open = new Open())
        {
            var controlled = open.Terminals.Add(idle: false);
            var stuck = open.Terminals.Add(idle: false);
            open.Terminals.GiveToAnotherWindow(controlled.Id);
            open.Terminals.Stuck.Add(stuck.Id);
            open.Wait(open.Window.Controller.RefreshListAsync());
            var button = (Button)Member(Member(open.Window, "sessionOverview"), "endBackground");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            open.Until(() => open.Asking, "The Explorer button asked nothing.");
            open.Answer("End terminals");
            open.Until(() => open.Said("Could not end"), "The terminal that failed to end was not named.");
            Require(open.Said("another window controls it."), "The skipped terminal was not named beside the failed one.");
        }
        using (var open = new Open())
        {
            var terminal = open.Terminals.Add(idle: false);
            open.Wait(open.Window.Controller.RefreshListAsync());
            var command = ((IEnumerable<WorkspaceCommand>)Invoke(open.Window, "Commands")!)
                .Single(item => item.Id == "background.end");
            var run = open.Question(command.Execute, "End 1 terminal in background?");
            open.Answer("End terminals");
            open.Finish(run);
            Require(!open.Terminals.Running(terminal.Id), "The palette entry did not end the terminal.");
        }
    }

    // The end of the terminal alone takes its screen away, before the close removes it.
    private static void AnotherScreenTakesThePlace()
    {
        foreach (var explicitly in new[] { false, true })
        {
            using var open = new Open();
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
                open.Window.Controller.Current is { CanWrite: true } current && current.Id == stays.Id,
                $"No other screen took the place of the closed one (End terminal: {explicitly}).");
        }
    }

    private static void ConnectionLostDuringTheClose()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        open.Terminals.DropsOnEnd = true;
        UiFailureReporter.Ledger.Expect("Session connection", typeof(SessionConnectionException));
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(!close.Result && open.Screens == 1 && open.Terminals.Running(terminal.Id) &&
            open.Said("could not be ended, so its pane stays."), "A lost connection removed the pane.");
    }

    // Windows does not wait for an answer when it shuts down.
    private static void ShutdownDuringTheNotice()
    {
        var shutdown = (WindowClosingEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs), Members, null,
            [WindowCloseReason.OSShutdown, false], null)!;
        using (var open = new Open())
        {
            var terminal = open.Terminals.Add(idle: false);
            open.Show(terminal);
            open.Window.ClosesAsLastWindow = () => true;
            open.Window.Close();
            open.Until(() => open.Asking, "The last window did not say what keeps running.");
            Invoke(Member(open.Window, "lifecycle"), "OnClosing", open.Window, shutdown);
            open.Until(() => !open.Window.IsVisible, "An open notice held up the shutdown.");
            Require(open.Terminals.Running(terminal.Id), "The shutdown ended a terminal.");
        }
        using (var panes = new Panes(idle: false, count: 1))
        {
            panes.Window.ClosesAsLastWindow = () => true;
            panes.Window.Close();
            panes.Until(() => panes.Asking, "The last pane window did not say what keeps running.");
            Invoke(panes.Window, "FinishClosing", panes.Window, shutdown);
            panes.Until(() => !panes.Window.IsVisible, "An open notice held up the shutdown of a pane window.");
            Require(panes.Terminals.Running(panes.Sessions[0]), "The shutdown ended a terminal.");
        }
    }

    // One answer for the status bar and the Explorer rows.
    private static void WhereATerminalIs()
    {
        using var open = new Open();
        var background = open.Terminals.Add(idle: false);
        var saved = open.Terminals.Add(idle: false);
        var window = open.Terminals.Add(idle: false);
        var screen = open.Terminals.Add(idle: false);
        var current = open.Terminals.Add(idle: false);
        // This window has read the saved sessions before the other one saves its own.
        open.Wait(open.Window.Controller.RefreshListAsync());
        open.Until(() => open.Count == "5 in background", $"The status bar does not count all: {open.Count}");
        Settle();
        using (var other = new Open(open))
        {
            other.Show(saved);
            other.Saved();
        }
        open.Window.OpenTerminalWindows = () => [new OtherWindow(window.Id)];
        open.Show(screen);
        open.Show(current);
        string Place(Guid id) => (string)Invoke(open.Window, "PlacementOf", id)!;
        open.Until(() => Place(saved.Id) == "In a saved session", $"A saved terminal is {Place(saved.Id)}.");
        Require(Place(background.Id) == "In background" && Place(window.Id) == "Open in another window" &&
            Place(screen.Id) == "Open in another screen",
            $"{Place(background.Id)}, {Place(window.Id)}, {Place(screen.Id)}");
        open.Until(() => open.Count == "1 in background", $"The status bar disagrees: {open.Count}");
    }

    // Lets posted work run, such as the handler of an exit that must find nothing left to do.
    private static void Settle()
    {
        var until = DateTime.UtcNow + TimeSpan.FromMilliseconds(300);
        SubstituteSessionHost.WaitUntil(() => DateTime.UtcNow > until, "Time stopped.");
    }
}
