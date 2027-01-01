using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static SubstituteWindow;

/// <summary>Terminals in background: ending them together, and what the last window says about them.</summary>
internal static class CloseRuleBackgroundViewChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            BackgroundTerminalsEndTogether();
            BackgroundEndingThroughControls();
            LastWindowSaysWhatKeepsRunning();
            ShutdownDuringTheNotice();
        });
        Console.WriteLine("PASS close rule: background terminals end together and the last window says what keeps running");
    }

    private static void BackgroundTerminalsEndTogether()
    {
        using var open = new SubstituteWindow();
        var free = open.Terminals.Add(idle: false);
        var controlled = open.Terminals.Add(idle: false);
        open.Terminals.GiveToAnotherWindow(controlled.Id);
        open.Wait(open.Window.Controller.RefreshListAsync());
        var end = () => (Task)typeof(TerminalWindow).GetMethod("EndBackgroundTerminalsAsync", Members)!
            .Invoke(open.Window, null)!;

        var run = open.Question(end, "End 2 terminals in background?");
        open.Press(Key.Escape, PhysicalKey.Escape);
        open.Finish(run);
        Require(open.Terminals.Running(free.Id) && !open.Terminals.AskedToEnd(free.Id), "Cancel ended a terminal.");

        run = open.Question(end, "End 2 terminals in background?");
        open.Answer("End terminals");
        open.Finish(run);
        Require(!open.Terminals.Running(free.Id) && open.Terminals.Running(controlled.Id) &&
            open.Said("another window controls it."), "A controlled terminal was not skipped and named.");
    }

    private static void BackgroundEndingThroughControls()
    {
        using (var open = new SubstituteWindow())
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
        using (var open = new SubstituteWindow())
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

    private static void LastWindowSaysWhatKeepsRunning()
    {
        var preferences = DesktopPreferencesStore.Open();
        preferences.Update(current => current with { SilenceRunningNotice = false });
        try
        {
            var open = new SubstituteWindow();
            var terminal = open.Terminals.Add(idle: true);
            open.Show(terminal);
            open.Window.ClosesAsLastWindow = () => true;
            open.Window.Close();
            open.Until(() => open.Asking, "The last window closed without saying what keeps running.");
            Require(AlDialogHost.For(open.Window).Title == "Close window?" && open.Dialog.GetVisualDescendants()
                .OfType<TextBlock>().Any(label => label.Text == "1 terminal keeps running. Open AL to return to it."),
                "The notice of the last window has another text.");
            open.Press(Key.Escape, PhysicalKey.Escape);
            Dispatcher.UIThread.RunJobs();
            Require(open.Window.IsVisible, "Cancel closed the window.");

            open.Window.Close();
            open.Until(() => open.Asking, "The notice did not come again.");
            open.Dialog.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            open.Answer("Close window");
            open.Until(() => !open.Window.IsVisible, "Close window left the window open.");
            Require(open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
                "Closing the window ended a terminal.");
            Require(preferences.ReadForStart().Preferences.SilenceRunningNotice, "Do not show again was not saved.");
            open.Dispose();

            using var silenced = new SubstituteWindow();
            var other = silenced.Terminals.Add(idle: false);
            silenced.Show(other);
            silenced.Window.ClosesAsLastWindow = () => true;
            silenced.Window.Close();
            silenced.Until(() => !silenced.Window.IsVisible, "A silenced notice still held the window.");
            Require(silenced.Terminals.Running(other.Id), "Closing the window ended a terminal.");
        }
        finally { preferences.Update(current => current with { SilenceRunningNotice = false }); }
    }

    // Windows does not wait for an answer when it shuts down.
    private static void ShutdownDuringTheNotice()
    {
        var shutdown = (WindowClosingEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs), Members, null,
            [WindowCloseReason.OSShutdown, false], null)!;
        using var open = new SubstituteWindow();
        var terminal = open.Terminals.Add(idle: false);
        open.Show(terminal);
        open.Window.ClosesAsLastWindow = () => true;
        open.Window.Close();
        open.Until(() => open.Asking, "The last window did not say what keeps running.");
        Invoke(Member(open.Window, "lifecycle"), "OnClosing", open.Window, shutdown);
        open.Until(() => !open.Window.IsVisible, "An open notice held up the shutdown.");
        Require(open.Terminals.Running(terminal.Id), "The shutdown ended a terminal.");
    }
}
