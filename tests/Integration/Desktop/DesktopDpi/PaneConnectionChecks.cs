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
