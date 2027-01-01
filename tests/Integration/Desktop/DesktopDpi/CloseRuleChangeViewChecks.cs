using AL.Desktop;
using static SubstituteWindow;

/// <summary>What changes while a close is under way is neither ended nor forgotten.</summary>
internal static class CloseRuleChangeViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            BusyAfterTheAnswer();
            WriterLostDuringTheQuestion();
            WindowClosedDuringTheQuestion();
            OpenedElsewhereDuringTheQuestion();
            ChangedWhileLooking();
        });
        Console.WriteLine("PASS close rule: a terminal that changed during the close is not ended");
    }

    private static void BusyAfterTheAnswer()
    {
        using var open = new SubstituteWindow();
        open.Terminals.StartsProgramAfterAnswer = true;
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && open.Screens == 1 &&
            open.Said("so it was not ended and its pane stays."),
            "A terminal that became busy after the query was ended or lost its pane.");
        Require(open.Saved().SequenceEqual([terminal.Id]), "The kept pane is missing from the saved layout.");
    }

    private static void WriterLostDuringTheQuestion()
    {
        using var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Terminals.GiveToAnotherWindow(terminal.Id);
        open.Answer("End terminal");
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && open.Screens == 1 &&
            open.Said("so it was not ended and its pane stays."),
            "A terminal that another window took was ended from here, or lost its pane.");
    }

    private static void WindowClosedDuringTheQuestion()
    {
        var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Dispose();
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
            "Closing the window while the question was open ended the terminal.");
    }

    private static void OpenedElsewhereDuringTheQuestion()
    {
        using var open = new SubstituteWindow();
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
        using var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: true);
        var second = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var changed = new TaskCompletionSource();
        open.Terminals.IdleAnswered = changed.Task;
        ConnectedFixture.Active(open.Window).IdleAnswerLimit = CheckLimits.Hang;
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Until(() => open.Terminals.Asked.Any(call => call.Op == "terminal.idle"), "The host was not asked.");
        open.Split(screen, second);
        changed.SetResult();
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id) &&
            open.Said("Something changed"), "A close that was given up said nothing, or ended the terminal.");
    }
}
