using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;

// The pane that a screen opened with moves like any other, with its program running and its writer.
internal static partial class PaneKindChecks
{
    private static readonly ConnectionProfile Server = new(Guid.NewGuid(), "Build box", ConnectionProtocol.Ssh,
        "build.example", null, null);

    private static void MovesThePaneThatOpenedAScreen()
    {
        foreach (var alone in (bool[])[false, true])
        {
            MovesItToAnotherScreen(alone);
            MovesItToANewWindow(alone);
        }
        MovesItToANewScreen();
    }

    // The first pane of its screen, selected, alone or with a second pane beside it.
    private static (Guid Terminal, Guid Pane) OpenPane(Shared shared, PaneWindow open, bool alone)
    {
        var terminal = shared.Terminals.Add(false);
        open.Select(terminal);
        var pane = open.PaneOf(terminal.Id);
        if (!alone)
        {
            open.Split();
            open.Activate(pane);
            open.Until(() => open.Shows(terminal.Id) && open.Active.CanWrite, "The first pane was not selected.");
        }
        open.Describe(pane, terminal.Id);
        return (terminal.Id, pane);
    }

    private static void MovesItToAnotherScreen(bool alone)
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var other = shared.Terminals.Add(false);
        open.Select(other);
        var destination = open.ScreenOf(other.Id);
        var (terminal, pane) = OpenPane(shared, open, alone);
        open.Do(open.ActiveHandle().MoveAsync(new(destination, InNewWindow: false)));
        open.Until(() => open.Displayed == destination && open.Panes(destination) == 2 && open.Shows(terminal) &&
            open.Active.CanWrite, "The first pane did not join the other screen with its writer.");
        Require(open.Screens == (alone ? 1 : 2) && open.PaneOf(terminal) == pane && shared.Terminals.Running(terminal),
            "The move changed more than the screen of the pane.");
        open.RequireDescribed(terminal);
    }

    private static void MovesItToANewScreen()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var (terminal, pane) = OpenPane(shared, open, alone: false);
        var home = open.ScreenOf(terminal);
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        open.Until(() => open.Screens == 2 && open.Displayed == open.ScreenOf(terminal) && open.Shows(terminal) &&
            open.Active.CanWrite, "The first pane did not get a screen of its own with its writer.");
        var screen = open.ScreenOf(terminal);
        Require(screen != home && open.Panes(home) == 1 && open.PaneOf(terminal) == pane &&
            shared.Terminals.Running(terminal), "The move to a new screen changed more than the screen of the pane.");
        open.RequireDescribed(terminal);
        // The only pane of a screen has a screen of its own already, so nothing changes.
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        Require(open.Screens == 2 && open.ScreenOf(terminal) == screen && open.Active.CanWrite,
            "Moving the only pane of a screen to a new screen changed something.");
    }

    private static void MovesItToANewWindow(bool alone)
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var (terminal, _) = OpenPane(shared, open, alone);
        TerminalWindow? opened = null;
        using var watch = Window.WindowOpenedEvent.AddClassHandler<TerminalWindow>((window, _) => opened = window);
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewWindow));
        Require(opened is not null, "Moving a pane to a new window opened none.");
        using var other = new PaneWindow(shared, opened!);
        other.Until(() => other.Screens == 1 && other.Shows(terminal) && other.Active.CanWrite,
            "The other window does not control the moved terminal.");
        Require(open.Screens == (alone ? 0 : 1) && shared.Terminals.Running(terminal) && !open.Saves(terminal),
            "The window that the pane left still has it.");
        other.RequireDescribed(terminal);
    }

    private sealed partial class PaneWindow
    {
        /// <summary>A window that another one opened, which reaches the same host already.</summary>
        internal PaneWindow(Shared shared, TerminalWindow opened)
        {
            this.shared = shared;
            Window = opened;
        }

        /// <summary>Gives the pane a name, a text size and a connection, which belong to it wherever it is.</summary>
        internal void Describe(Guid pane, Guid terminal)
        {
            Read<Dictionary<Guid, string>>("paneNames")[pane] = "Build";
            State.Views[pane].SetFontSize(19, isOverride: true);
            Read<Dictionary<Guid, ConnectionProfile>>("sshProfiles")[terminal] = Server;
        }

        internal bool Saves(Guid terminal) => Saved(terminal).Any();

        internal void RequireDescribed(Guid terminal) => Require(
            Saved(terminal).ToArray() is [{ DisplayName: "Build", FontSizeDip: 19 } saved] &&
            saved.ConnectionProfileId == Server.Id && saved.ConnectionDestination == "build.example",
            "A moved pane lost its name, text size or connection, or is saved twice.");

        private IEnumerable<WorkspacePaneSnapshot> Saved(Guid terminal) =>
            (Window.CaptureMainWindow()?.Tabs ?? []).SelectMany(tab => tab.Root.EnumeratePanes())
                .Where(pane => pane.Session?.SessionId == terminal);
    }
}
