using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

// Each pane has a connection of its own: what it does through it does not wait for the person to select the pane.
internal static class PaneConnectionChecks
{
    internal static void Run()
    {
        PaneHost.InUiContext(() =>
        {
            SizesThePaneThatIsNotSelected();
            RevivesPanesAfterTheFirstTryFails();
            BindsAnExtensionToTheActivePane();
            SaysThatAFullHostRefusedTheNewPane();
            KeepsAPaneOffScreenQuiet();
            LeavesATerminalWithoutAWarning();
            LeavesATerminalBeforeItsPaneGoes();
            ReadsAFreshListAfterAChange();
        });
        Console.WriteLine("PASS unselected panes are sized, lost panes come back, extensions get the active pane");
    }

    // A program must learn the new size of its pane also while another pane has the keyboard.
    private static void SizesThePaneThatIsNotSelected()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        RequireSizes(shared, open, "after a split", first.Id, second);
        var narrow = open.View(first.Id).Terminal.GridSize;
        open.Window.Width = 1300;
        open.Until(() => open.View(first.Id).Terminal.GridSize != narrow, "The window did not grow.");
        RequireSizes(shared, open, "after the window grew", first.Id, second);
    }

    // Each connection comes back by itself only once, and a host that is full refuses that try.
    private static void RevivesPanesAfterTheFirstTryFails()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        var other = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        open.Select(other);
        shared.Host.Refusal = Full;
        open.Lose();
        Require(!open.View(first.Id).Controller.Connected && !open.View(other.Id).Controller.Connected,
            "A refused pane says that it is connected.");
        shared.Host.Refusal = null;
        open.Do(open.Window.Controller.StartAsync());
        open.Until(() => open.Writes(first.Id) && open.Writes(second) && open.Writes(other.Id),
            "Reconnect did not bring every pane back.");

        // Only a pane of a screen that is not shown loses its connection. Showing the screen brings it back.
        shared.Host.Refusal = Full;
        open.Lose(open.View(first.Id).Controller);
        shared.Host.Refusal = null;
        open.Do(open.Invoke("SelectViewAsync", (Guid?)open.ScreenOf(first.Id)));
        open.Until(() => open.Writes(first.Id), "Showing a screen did not bring its pane back.");
    }

    // A new pane takes two connections, one that starts its terminal and its own. A full host refuses either.
    private static void SaysThatAFullHostRefusedTheNewPane()
    {
        foreach (var free in (int[])[0, 1])
        {
            using var shared = new PaneHost();
            using var open = new PaneWindow(shared);
            var terminal = shared.Terminals.Add(true);
            open.Select(terminal);
            var left = free;
            shared.Host.Refusal = () => left-- > 0 ? null : Full();
            open.Do(open.Invoke("SplitWorkspaceAsync", WorkspaceAxis.Horizontal));
            var said = open.Window.Notices.History.Select(notice => notice.Text).ToArray();
            Require(open.Panes(open.Displayed!.Value) == 1 &&
                said.Contains(SessionFailure.DescribeProtocol(SessionErrorCodes.HostBusy)) &&
                !said.Any(text => text.Contains("changed", StringComparison.Ordinal)),
                $"A refused pane said: {string.Join(" | ", said)}");
        }
    }

    private static Exception Full() => new SessionProtocolException(SessionErrorCodes.HostBusy);

    // An extension that runs beside one terminal takes the one that the person types into.
    private static void BindsAnExtensionToTheActivePane()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        foreach (var terminal in new[] { second, first.Id })
        {
            open.Activate(open.PaneOf(terminal));
            open.Until(() => open.Shows(terminal) && open.Active.CanWrite, "A pane was not selected.");
            Require(open.ExtensionTarget()?.Target.Id == terminal, "An extension would not get the active terminal.");
        }
    }

    // A pane off screen does not ask for the list, draws nothing and tells the window only of its terminal.
    private static void KeepsAPaneOffScreenQuiet()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        var other = shared.Terminals.Add(true);
        open.Select(first);
        open.Select(other);
        var hidden = open.View(first.Id);
        var shown = open.View(other.Id);

        var asked = shared.Lists.ToDictionary();
        open.Until(() => shared.Lists.Any(pair => pair.Value >= asked.GetValueOrDefault(pair.Key) + 3),
            "The link of the window does not ask for the list.");
        Require(shared.Lists.Count(pair => pair.Value > asked.GetValueOrDefault(pair.Key)) == 1,
            "A pane asks for the list as well.");

        var drawn = hidden.Terminal.SearchFrame;
        var read = hidden.Controller.Frame;
        open.Until(() => !ReferenceEquals(hidden.Controller.Frame, read), "A pane off screen is not read.");
        Require(ReferenceEquals(hidden.Terminal.SearchFrame, drawn), "A pane off screen draws what no one sees.");
        Require(ReferenceEquals(hidden.Latest().SearchFrame, hidden.Controller.Frame),
            "A reader of a pane off screen gets an old frame.");

        var (heardHidden, heardShown) = (0, 0);
        hidden.StateChanged += () => heardHidden++;
        shown.StateChanged += () => heardShown++;
        var change = typeof(SessionController).GetMethod("OnChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        change.Invoke(hidden.Controller, []);
        change.Invoke(shown.Controller, []);
        Require(heardHidden == 0 && heardShown > 0, "A pane off screen makes the window look again without a reason.");

        var pane = hidden.PaneId;
        shared.Terminals.Exit(first.Id, 3);
        open.Until(() => open.Ended(pane)?.Contains("code 3", StringComparison.Ordinal) == true,
            "The end of a program off screen went unnoticed.");
    }

    // A new pane takes its terminal over from the connection that started it, which reads it until it has left.
    private static void LeavesATerminalWithoutAWarning()
    {
        using var shared = new PaneHost { RefusesReadsWhileLeaving = true };
        using var open = new PaneWindow(shared);
        open.Select(shared.Terminals.Add(true));
        open.Split();
        Require(!open.Window.Notices.History.Any(notice => notice.Severity >= NoticeSeverity.Warning),
            $"Leaving a terminal raised a warning: {open.Window.Notices.Current?.Text}");
    }

    // The list that the window reads right after must show the terminal as free.
    private static void LeavesATerminalBeforeItsPaneGoes()
    {
        using var shared = new PaneHost { NoticesAClosedConnectionLate = true };
        using var open = new PaneWindow(shared);
        open.Select(shared.Terminals.Add(true));
        var second = open.Split();
        open.Do(open.Invoke("MoveToBackgroundAsync", open.Displayed!.Value, open.PaneOf(second)));
        Require(shared.Terminals.Running(second) && !shared.Terminals.HasWriter(second),
            "A pane that went to background did not leave its terminal first.");
    }

    // The window reads the list after a change, also when the list is being read already.
    private static void ReadsAFreshListAfterAChange()
    {
        using var shared = new PaneHost();
        using var open = new PaneWindow(shared);
        open.Select(shared.Terminals.Add(true));
        var second = open.Split();
        var asked = shared.AnswerNextListLate();
        open.Until(() => asked.IsCompleted, "The list was not asked for.");
        open.Do(open.Invoke("MoveToBackgroundAsync", open.Displayed!.Value, open.PaneOf(second)));
        Require(open.Window.Controller.Sessions.SingleOrDefault(info => info.Id == second)?.Epoch ==
                shared.Terminals.Epoch(second),
            "The window shows what the list said before the pane left.");
    }

    private static void RequireSizes(PaneHost shared, PaneWindow open, string when, params Guid[] terminals)
    {
        foreach (var terminal in terminals)
        {
            var view = open.View(terminal).Terminal;
            open.Until(() => shared.Sizes.TryGetValue(terminal, out var told) && told == view.GridSize,
                $"A terminal does not have the size of its pane {when}.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
