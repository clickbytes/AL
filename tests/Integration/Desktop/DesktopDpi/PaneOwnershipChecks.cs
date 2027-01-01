using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

// What belongs to a pane survives a move and a lost SSH connection.
internal static class PaneOwnershipChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly ConnectionProfile Profile = new(Guid.NewGuid(), "Build box",
        ConnectionProtocol.Ssh, "build.example", null, null);

    internal static void Run()
    {
        CheckMoveKeepsEverything();
        CheckScreenMoveKeepsEverything();
        CheckMovedTerminalIsStoredOnce();
        CheckLostConnectionKeepsItsScreen();
        CheckLostConnectionBesideAnotherPane();
        CheckNormalExitCloses();
        CheckFailedExitKeepsItsPane();
        CheckHiddenScreenKeepsItsPane();
        CheckRestartedHostKeepsTheScreen();
        Console.WriteLine("PASS a pane keeps what belongs to it on a move and after a lost SSH connection");
    }

    private static SessionInfo Ssh(bool exited = false) => new(Guid.NewGuid(), "ssh", 14001, 1, 1, !exited, exited);

    private static void CheckMoveKeepsEverything()
    {
        var session = Ssh();
        using var source = new Open(session);
        using var target = new Open(session);
        source.Describe(session, "Build", 19);
        source.Invoke("CopyPaneIdentity", target.Window, source.Screen, session.Id, (int?)19);
        var moved = target.Saved();
        Require(moved.DisplayName == "Build" && moved.FontSizeDip == 19, "A moved pane lost its name or text size.");
        Require(moved.ConnectionProfileId == Profile.Id && moved.ConnectionDestination == "build.example",
            "A moved SSH pane lost its connection profile.");
    }

    private static void CheckScreenMoveKeepsEverything()
    {
        var session = Ssh();
        using var source = new Open(session);
        using var target = new Open(null);
        source.Describe(session, "Build", 19);
        var tab = source.Window.CaptureMainWindow()!.Tabs.Single();
        var generation = Guid.NewGuid();
        var pane = (WorkspacePaneSnapshot)tab.Root;
        tab = tab with { Root = pane with { Session = new(generation, session.Id) } };
        IReadOnlyList<WorkspacePaneRestore> plans = [new(pane.Id, pane.ProfileId,
            WorkspaceRestoreStatus.AttachAvailable, new(generation, session.Id))];
        var staged = (Task)target.Invoke("CreateRestoredScreenAsync", tab, plans, true)!;
        target.Invoke("InstallRestoredScreen", staged.GetType().GetProperty("Result")!.GetValue(staged));
        var moved = target.Saved();
        Require(moved.DisplayName == "Build" && moved.FontSizeDip == 19 && moved.ConnectionProfileId == Profile.Id &&
            moved.ConnectionDestination == "build.example", "A moved screen lost something of its pane.");
    }

    // The old known state of the source still holds the moved terminal and would bring it back twice.
    private static void CheckMovedTerminalIsStoredOnce()
    {
        var session = new SessionInfo(Guid.NewGuid(), "pwsh", 14002, 1, 1, true, false);
        using var source = new Open(session);
        source.Split(new SessionInfo(Guid.NewGuid(), "pwsh", 14003, 1, 1, true, false), activateOther: false);
        source.Describe(session, "Build", 19);
        var states = typeof(TerminalWindow).Assembly.GetType("AL.Desktop.KnownWindowStates")!;
        var table = states.GetField("States", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var known = states.GetNestedType("Known", BindingFlags.NonPublic)!;
        table.GetType().GetMethod("AddOrUpdate")!.Invoke(table,
            [source.Window, Activator.CreateInstance(known, source.Window.CaptureMainWindow(), 0L)]);

        source.Connect(true);
        try { ((Task)source.Invoke("MovePrimaryPaneAsync", false)!).GetAwaiter().GetResult(); }
        finally { source.Connect(false); }

        var last = states.GetMethod("Last", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source.Window]);
        var state = (WorkspaceWindowSnapshot?)last?.GetType().GetProperty("State")!.GetValue(last);
        Require(state is not null && state.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .All(pane => pane.Id != source.Screen), "The source window still stores the moved terminal.");
        var moved = state!.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .SingleOrDefault(pane => pane.DisplayName is not null);
        Require(moved is { DisplayName: "Build", FontSizeDip: 19 },
            "The primary pane lost its name or text size on its new screen.");
    }

    private static void CheckLostConnectionKeepsItsScreen()
    {
        var session = Ssh();
        using var open = new Open(session);
        var screen = open.Screen;
        open.Describe(session, "Build", 19);
        var picture = open.Lose(open.Window.Controller, session);
        open.HostRemoved();

        Require(open.Tabs.Views.Count == 1 && open.Tabs.Views[0].ViewId == screen,
            "A lost SSH connection closed its screen.");
        var view = open.State.Views.GetValueOrDefault(screen);
        Require(view is not null && view.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "EndedReconnect") &&
            view.EndedText == EndedPaneRule.LostSsh, "The lost pane offers no Reconnect.");
        Require(ReferenceEquals(Shown(view!.Terminal), picture), "The lost pane does not keep its last screen.");
        Require(view.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "Connection ended"),
            "The lost pane does not say that the connection ended.");
        var saved = open.Saved();
        Require(saved.ConnectionProfileId == Profile.Id && saved.DisplayName == "Build" && saved.FontSizeDip == 19 &&
            saved.ConnectionDestination == "build.example", "The lost pane is not saved as a restored SSH pane.");
        Require(((IEnumerable<WorkspaceCommand>)open.Invoke("FailedSshCommands")!).Any(c => c.Id == "ssh.reconnect"),
            "The palette offers no Reconnect SSH.");
    }

    private static void CheckLostConnectionBesideAnotherPane()
    {
        var session = new SessionInfo(Guid.NewGuid(), "pwsh", 14004, 1, 1, true, false);
        var ssh = Ssh();
        using var open = new Open(session);
        var other = open.Split(ssh, activateOther: true);
        open.Profiles[ssh.Id] = Profile;
        open.Lose(open.State.Views[other].Controller, ssh);
        var view = open.State.Views.GetValueOrDefault(other);
        Require(view is not null && view.Controller.Current is null && open.State.Layouts[open.Screen].Panes.Count == 2 &&
            view.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "EndedReconnect"),
            "A lost SSH pane beside another pane offers no Reconnect.");
    }

    private static void CheckNormalExitCloses()
    {
        var session = Ssh();
        using var open = new Open(session);
        open.End(open.Window.Controller, session, 0);
        open.HostRemoved();
        Require(open.Tabs.Views.Count == 0, "A normal exit no longer closes the screen.");
    }

    private static void CheckFailedExitKeepsItsPane()
    {
        var session = Shell(14005);
        using var open = new Open(session);
        var screen = open.Screen;
        var picture = open.End(open.Window.Controller, session, 3);
        open.HostRemoved();
        var view = open.State.Views.GetValueOrDefault(screen);
        Require(open.Tabs.Views.Count == 1 && view?.EndedText == "PowerShell 7 ended with code 3",
            "A shell that failed lost its pane: " + view?.EndedText);
        Require(ReferenceEquals(Shown(view!.Terminal), picture), "The ended pane does not keep its last screen.");
        Require(view.GetVisualDescendants().OfType<Button>().Select(button => button.Name)
            .Count(name => name is "EndedStartAgain" or "EndedClosePane") == 2, "The ended pane offers no actions.");
    }

    // Nothing reads the terminal of a screen that is not shown.
    private static void CheckHiddenScreenKeepsItsPane()
    {
        var hidden = Shell(14006);
        var shown = Shell(14007);
        using var open = new Open(hidden);
        var screen = open.Screen;
        open.Show(shown, hidden);
        open.List(shown);
        Require(open.Tabs.Views.Count == 2 && open.State.Views.GetValueOrDefault(screen)?.EndedText == EndedPaneRule.Gone,
            "A screen that was not shown vanished with its terminal.");
    }

    private static void CheckRestartedHostKeepsTheScreen()
    {
        var session = Shell(14008);
        using var open = new Open(session);
        var screen = open.Screen;
        Open.SetCurrent(open.Window.Controller, null);
        open.Restart();
        open.HostRemoved();
        open.Connect(false);
        Require(open.Tabs.Views.Count == 1 &&
            open.State.Views.GetValueOrDefault(screen)?.EndedText == EndedPaneRule.Restarted,
            "A restarted host took a screen away without saying why.");
    }

    private static SessionInfo Shell(int process) => new(Guid.NewGuid(), "pwsh", process, 1, 1, true, false);

    private static object? Shown(TerminalView terminal) =>
        typeof(TerminalView).GetField("frame", Members)!.GetValue(terminal);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Open : IDisposable
    {
        internal TerminalWindow Window { get; } = new(diagnostic: true) { Width = 900, Height = 580 };
        internal WindowPaneState State { get; }
        internal Guid Screen { get; }

        internal Open(SessionInfo? session)
        {
            Window.Show();
            State = (WindowPaneState)Member("paneState")!;
            if (session is null) return;
            SetCurrent(Window.Controller, session);
            typeof(SessionController).GetProperty("Sessions")!.SetValue(Window.Controller, new[] { session });
            Window.RefreshInventory(Window.Controller.Sessions, session, connected: true);
            Screen = State.DisplayedScreen ?? throw new InvalidOperationException("No screen for the session.");
        }

        internal WorkspaceTabs Tabs => (WorkspaceTabs)Member("tabs")!;
        internal Dictionary<Guid, ConnectionProfile> Profiles => (Dictionary<Guid, ConnectionProfile>)Member("sshProfiles")!;

        private object? Member(string name) =>
            typeof(TerminalWindow).GetField(name, Members) is { } field ? field.GetValue(Window)
                : typeof(TerminalWindow).GetProperty(name, Members)!.GetValue(Window);

        internal object? Invoke(string method, params object?[] arguments) =>
            typeof(TerminalWindow).GetMethod(method, Members)!.Invoke(Window, arguments);

        internal void Describe(SessionInfo session, string name, int size)
        {
            Profiles[session.Id] = Profile;
            ((Dictionary<Guid, string>)Member("paneNames")!)[Screen] = name;
            ((Dictionary<Guid, int>)Member("fontSizes")!)[Screen] = size;
        }

        internal Guid Split(SessionInfo session, bool activateOther)
        {
            var primary = State.Layouts[Screen].Panes.Single();
            var other = new WorkspacePane(Guid.NewGuid(), session.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    activateOther ? other.PaneId : primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var view = new WorkspacePaneView(other, _ => { }, TerminalTheme.Carbon, Window.InputScopes);
            State.Views.Add(other.PaneId, view);
            SetCurrent(view.Controller, session);
            Invoke("ConfigurePaneMenu", other, view);
            Invoke("ShowPaneLayout", layout);
            Dispatcher.UIThread.RunJobs();
            return other.PaneId;
        }

        // What the output reader reports when the SSH client exits with code 255.
        internal TerminalFrame Lose(SessionController controller, SessionInfo session) => End(controller, session, 255);

        // What the output reader reports when a terminal that it follows ends.
        internal TerminalFrame End(SessionController controller, SessionInfo session, int code)
        {
            var frame = new TerminalFrame(1, 80, 24, 0, 0, true, false, false, [], []);
            SetCurrent(controller, session with { Exited = true, CanWrite = false });
            var ended = new SessionEnd(session.Id, session.Shell, SessionEndReason.Exited, code, 60_000, frame);
            var told = (Delegate?)typeof(SessionController).GetField("TerminalEnded", Members)!.GetValue(controller);
            told!.DynamicInvoke(new EndedTerminal(session, Guid.Empty, ended, frame));
            SetCurrent(controller, null);
            Invoke("Refresh");
            Dispatcher.UIThread.RunJobs();
            return frame;
        }

        /// <summary>Opens a screen for a second terminal. The first one stays listed.</summary>
        internal void Show(SessionInfo session, SessionInfo first)
        {
            SetCurrent(Window.Controller, session);
            typeof(SessionController).GetProperty("Sessions")!.SetValue(Window.Controller, new[] { first, session });
            Window.RefreshInventory(Window.Controller.Sessions, session, connected: true);
            Dispatcher.UIThread.RunJobs();
        }

        internal void List(params SessionInfo[] sessions)
        {
            typeof(SessionController).GetProperty("Sessions")!.SetValue(Window.Controller, sessions);
            Window.RefreshInventory(Window.Controller.Sessions, Window.Controller.Current, connected: true);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Puts another host in place of the one that listed the terminals.</summary>
        internal void Restart()
        {
            ConnectedFixture.StopResizing(Window);
            var connection = ConnectedFixture.Uncalled();
            var client = typeof(Connection).GetFields(Members).Single(field => field.FieldType == typeof(SessionClient))
                .GetValue(connection)!;
            typeof(SessionClient).GetField("<Generation>k__BackingField", Members)!.SetValue(client, Guid.NewGuid());
            var host = typeof(SessionController).GetField("host", Members)!.GetValue(Window.Controller)!;
            host.GetType().GetProperty("Current", Members)!.SetValue(host, connection);
        }

        // Screens follow the terminals only while a host is connected. No call is made, so an empty connection is enough.
        internal void Connect(bool connected)
        {
            ConnectedFixture.StopResizing(Window);
            var host = typeof(SessionController).GetField("host", Members)!.GetValue(Window.Controller)!;
            host.GetType().GetProperty("Current", Members)!.SetValue(host, connected ? ConnectedFixture.Uncalled() : null);
        }

        internal void HostRemoved() => List();

        internal WorkspacePaneSnapshot Saved() =>
            Window.CaptureMainWindow()!.Tabs.Single().Root.EnumeratePanes().Single();

        internal static void SetCurrent(SessionController controller, SessionInfo? session)
        {
            var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
            attachment.GetType().GetProperty("Current", Members)!.SetValue(attachment, session);
        }

        public void Dispose() => Window.Close();
    }
}
