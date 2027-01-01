using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>What Close pane, Close screen, Move to background and closing a window do to the terminals.</summary>
internal static partial class CloseRuleViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
        try
        {
            IdleTerminalEnds();
            BusyTerminalAsks();
            UnknownIsNeverIdle();
            BusyAfterTheAnswer();
            ScreenAsksOnce();
            PanesThatNeverEnd();
            WriterLostDuringTheQuestion();
            WindowClosedDuringTheQuestion();
            HostOffline();
            BackgroundTerminalsEndTogether();
            LastWindowSaysWhatKeepsRunning();
            PaneControls();
            ProjectsAndLimit();
            Safeguards();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS close rule: idle ends, busy or unknown asks once, shared and read-only terminals stay");
    }

    private static void IdleTerminalEnds()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(close.Result && !open.Asking && !open.Terminals.Running(terminal.Id),
            "An idle terminal did not end without a question.");
        Require(open.Screens == 0 && open.Saved().Count == 0, "The closed last screen stayed in the saved layout.");
        CheckRestoreWithoutScreens(open);
    }

    // The saved session has no screens, so it restores as Home and starts nothing.
    private static void CheckRestoreWithoutScreens(Open closed)
    {
        var snapshot = WorkspaceStorage.Open().Latest(closed.Window.Workspace.Id)!;
        var created = 0;
        using var host = new SubstituteSessionHost
        {
            Answers = (request, reply) =>
            {
                if (request.Op == "create") Interlocked.Increment(ref created);
                return closed.Terminals.AnswerAsync(request, reply);
            }
        };
        var restored = new TerminalWindow(true, new WorkspaceContext(snapshot.Info.WorkspaceId)) { Width = 900, Height = 580 };
        host.Serve(restored.Controller);
        var plans = WorkspaceRestorePlanner.Plan(snapshot, new HashSet<string> { "cmd" },
            TerminalTheme.All.Select(theme => theme.Name).ToHashSet(), null);
        SubstituteSessionHost.Wait((Task)Invoke(restored, "ShowRestoredMainWindowAsync", snapshot.Windows.Single(), plans,
            false, null, false)!);
        try
        {
            VisualConsistencyChecks.Flush(restored);
            Require(((WorkspaceTabs)Member(restored, "tabs")).Views.Count == 0 &&
                restored.GetVisualDescendants().OfType<Button>()
                    .Any(button => button.Name == "HomeNewTerminal" && button.IsEffectivelyVisible),
                "A session without screens did not restore as Home.");
            Require(created == 0, "Restoring a session without screens started a terminal.");
        }
        finally
        {
            restored.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void BusyTerminalAsks()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);

        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        var activity = open.Window.GetVisualDescendants().OfType<StatusBarView>().Single().Activity;
        Require(!activity.IsVisible, "A pending question still shows the terminal check as busy.");
        var cancel = open.Button("Cancel");
        Require(cancel is { IsDefault: true, IsCancel: true, IsFocused: true } &&
            open.Buttons.Count(button => button.IsDefault) == 1, "Cancel is not the default answer.");
        open.Press(Key.Enter, PhysicalKey.Enter);
        open.Finish(close);
        Require(activity.IsVisible, "Cancelling a question did not restore status bar feedback.");
        Require(!close.Result && open.Untouched(terminal) && open.Window.Notices.Current is
            { Text: "Nothing was closed.", Severity: NoticeSeverity.Information },
            "Enter did not cancel the question, or a cancelled close was not said as information.");

        close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Press(Key.Escape, PhysicalKey.Escape);
        open.Finish(close);
        Require(!close.Result && open.Untouched(terminal), "Esc did not cancel the question.");

        close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        var again = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(again);
        Require(!again.Result && open.Asking && open.Window.Notices.Current is { Text: var busy } &&
            busy.Contains("still busy"), "A second action asked a second question, or said nothing.");
        open.Answer("Move to background");
        open.Finish(close);
        Require(close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id) &&
            open.Screens == 0 && open.Said("keeps running in background."), "Move to background did not keep it running.");
        open.Until(() => open.Count == "1 in background", $"The status bar does not count it: {open.Count}");
        Require(open.Saved().Count == 0, "A pane moved to background came back with the saved layout.");

        using var ended = new Open();
        var other = ended.Terminals.Add(idle: false);
        var (otherScreen, otherPane) = ended.Show(other);
        close = ended.Question(() => ended.Window.ClosePaneAsync(otherScreen, otherPane), "Close pane?");
        ended.Answer("End terminal");
        ended.Finish(close);
        Require(close.Result && !ended.Terminals.Running(other.Id) && ended.Screens == 0,
            "End terminal did not end it and remove the pane.");
    }

    // Unknown, refused and late answers all have to ask.
    private static void UnknownIsNeverIdle()
    {
        foreach (var fail in new Action<Open>[]
        {
            _ => { },
            open => open.Terminals.RefuseIdle = true,
            open => open.Terminals.IdleDelay = TimeSpan.FromMilliseconds(800)
        })
        {
            using var open = new Open();
            fail(open);
            // The first case is a terminal whose host cannot tell. The others would be idle if they were heard.
            var unknown = !open.Terminals.RefuseIdle && open.Terminals.IdleDelay == TimeSpan.Zero;
            var terminal = open.Terminals.Add(idle: unknown ? null : true);
            var (screen, pane) = open.Show(terminal);
            var shown = ConnectedFixture.Active(open.Window);
            if (open.Terminals.IdleDelay > TimeSpan.Zero) shown.IdleAnswerLimit = TimeSpan.FromMilliseconds(100);
            if (open.Terminals.RefuseIdle)
                UiFailureReporter.Ledger.Expect("Idle state of a terminal", typeof(SessionProtocolException));
            var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
            open.Press(Key.Escape, PhysicalKey.Escape);
            open.Finish(close);
            Require(open.Untouched(terminal), "An unknown terminal was treated as idle.");
            // The late answer is read before the host goes. This call waits its turn behind it.
            open.Wait(shown.ReadEndAsync(terminal.Id));
        }
    }

    private static void BusyAfterTheAnswer()
    {
        using var open = new Open();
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

    private static void ScreenAsksOnce()
    {
        using var open = new Open();
        var first = open.Terminals.Add(idle: false);
        var second = open.Terminals.Add(idle: false);
        var (screen, _) = open.Show(first);
        open.Split(screen, second);

        var close = open.Question(() => open.Window.CloseScreenAsync(screen), "Close screen?");
        var text = string.Join(' ', open.Dialog.GetVisualDescendants().OfType<TextBlock>().Select(label => label.Text));
        Require(text.Contains("2 terminals on this screen may still be running something"),
            $"One question does not tell how many: {text}");
        open.Answer("End terminals");
        open.Finish(close);
        Require(close.Result && !open.Asking && !open.Terminals.Running(first.Id) &&
            !open.Terminals.Running(second.Id) && open.Screens == 0, "The answer did not apply to the whole screen.");
        Require(open.Said("2 ended"), "The close outcome did not count the two confirmed process exits.");
    }

    private static void PanesThatNeverEnd()
    {
        // Read-only here, because another window controls it.
        using (var open = new Open())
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
        using (var open = new Open())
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
        using (var open = new Open())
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

    private static void WriterLostDuringTheQuestion()
    {
        using var open = new Open();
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
        var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Dispose();
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
            "Closing the window while the question was open ended the terminal.");
    }

    // Without the host the view closes and nothing ends, whatever the terminal does.
    private static void HostOffline()
    {
        foreach (var wholeScreen in (bool[])[false, true])
        {
            using var open = new Open();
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

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
