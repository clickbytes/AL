using AL.Desktop;
using AL.Session.Client;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static SubstituteWindow;

/// <summary>The close rule itself: an idle terminal ends, a busy or unknown one asks once.</summary>
internal static class CloseRuleViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            IdleTerminalEnds();
            BusyTerminalAsks();
            UnknownIsNeverIdle();
            ScreenAsksOnce();
            AsksAboutAHiddenScreen();
            MixedScreen();
        });
        Console.WriteLine("PASS close rule: idle ends, busy or unknown asks once, shared and read-only terminals stay");
    }

    private static void IdleTerminalEnds()
    {
        using var open = new SubstituteWindow();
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
    private static void CheckRestoreWithoutScreens(SubstituteWindow closed)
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
        using var open = new SubstituteWindow();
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

        using var ended = new SubstituteWindow();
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
        foreach (var fail in new Action<SubstituteWindow>[]
        {
            _ => { },
            open => open.Terminals.RefuseIdle = true,
            open => open.Terminals.IdleDelay = TimeSpan.FromMilliseconds(800)
        })
        {
            using var open = new SubstituteWindow();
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

    private static void ScreenAsksOnce()
    {
        using var open = new SubstituteWindow();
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

    // The pane of a screen that is not shown keeps its writer, so closing it asks, and Cancel leaves the pane as it was.
    private static void AsksAboutAHiddenScreen()
    {
        using var open = new SubstituteWindow();
        var first = open.Terminals.Add(idle: false);
        var second = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(first);
        open.Show(second);
        var close = open.Question(() => open.Window.CloseScreenAsync(screen), "Close screen?");
        open.Answer("Cancel");
        open.Finish(close);
        Require(!close.Result && open.Screens == 2 && open.View(pane).Controller.Current is { CanWrite: true } &&
            open.Terminals.HasWriter(first.Id), "A cancelled question changed the pane of a hidden screen.");
    }

    // A screen with an idle, a busy and a read-only pane: each follows its own rule, with one question.
    private static void MixedScreen()
    {
        foreach (var answer in (string[])["Cancel", "Move to background", "End terminal"])
        {
            using var open = new SubstituteWindow();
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

        using var partly = new SubstituteWindow();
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
}
