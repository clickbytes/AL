using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;

// What belongs to a pane survives a move.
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
        Console.WriteLine("PASS a pane keeps what belongs to it on a move when it moves");
    }

    private static SessionInfo Ssh() => new(Guid.NewGuid(), "ssh", 14001, 1, 1, true, false);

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
        var states = typeof(TerminalWindow).Assembly.GetType("AL.Desktop.KnownWindowStates")!;
        var table = states.GetField("States", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var known = states.GetNestedType("Known", BindingFlags.NonPublic)!;
        table.GetType().GetMethod("AddOrUpdate")!.Invoke(table,
            [source.Window, Activator.CreateInstance(known, source.Window.CaptureMainWindow(), 0L)]);

        ((Task)source.Invoke("MovePrimaryPaneAsync", false)!).GetAwaiter().GetResult();

        var last = states.GetMethod("Last", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source.Window]);
        var state = (WorkspaceWindowSnapshot?)last?.GetType().GetProperty("State")!.GetValue(last);
        Require(state is not null && state.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .All(pane => pane.Id != source.Screen), "The source window still stores the moved terminal.");
    }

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
            var view = new WorkspacePaneView(other, _ => { }, TerminalTheme.Carbon);
            State.Views.Add(other.PaneId, view);
            SetCurrent(view.Controller, session);
            Invoke("ConfigurePaneMenu", other, view);
            Invoke("ShowPaneLayout", layout);
            Dispatcher.UIThread.RunJobs();
            return other.PaneId;
        }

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
