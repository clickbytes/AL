using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.VisualTree;

/// <summary>A window of its own in one of the three states of the tour, and everything that keeps it in that state.</summary>
internal sealed class TourScene : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly TourState state;
    private IDisposable? host;
    private TourHost? answers;
    private IDisposable? splitHost;
    private IDisposable? leadingHost;

    private TourScene(TourState state, TourComputer computer)
    {
        this.state = state;
        Computer = computer;
        // A fixed identifier, because pictures and saved data name the session by it.
        Window = new TerminalWindow(diagnostic: true, new WorkspaceContext(new Guid(0x0a1, 0, 0, new byte[8])))
        {
            Width = 1200, Height = 760
        };
    }

    internal bool Connected => state == TourState.Connected;
    internal TourComputer Computer { get; }
    internal TerminalWindow Window { get; }
    internal Pane? Split { get; private set; }

    /// <summary>The first pane of the shown screen.</summary>
    internal Pane Leading
    {
        get
        {
            var shown = ConnectedFixture.State(Window);
            var screen = shown.DisplayedScreen ?? throw new InvalidOperationException("No screen.");
            return shown.Views[shown.Layouts[screen].Panes.First().PaneId];
        }
    }

    /// <summary>Tasks that a step started and that end when the view closes.</summary>
    internal List<Task> Started { get; } = [];

    /// <summary>The window that a picture shows: a dialog with a window of its own, or the terminal window.</summary>
    internal Window Surface => Window.OwnedWindows.LastOrDefault(owned => owned.IsVisible) ?? (Window)Window;

    /// <summary>A view still reads the host or the saved sessions, so it does not show its result yet.</summary>
    internal bool Loading => ExchangePending || Window.Parts.Terminals.Resources.Monitor.Loading ||
        Surface is BudgetWindow budgets && (bool)Member(budgets, "busy")!;

    // The window and the panes borrow the same pipe in this fixture. A settings read can still
    // be queued behind a pane request even when the visible controls have stopped changing.
    private bool ExchangePending => host is not null && (!Window.Controller.Idle ||
        ConnectedFixture.State(Window).Views.Values.Any(pane => !pane.Controller.Idle));

    internal T Field<T>(string name) => (T)Member(Window, name)!;

    internal static object? Member(object owner, string name) =>
        owner.GetType().GetField(name, Members)!.GetValue(owner);

    internal static TourScene Open(TourState state, TourComputer computer)
    {
        // Every view starts without the sessions, layouts and projects that the views before it saved.
        RunData.RemoveWorkspaces();
        var scene = new TourScene(state, computer);
        try
        {
            scene.Build();
            return scene;
        }
        catch
        {
            scene.Dispose();
            throw;
        }
    }

    private void Build()
    {
        Computer.Isolate(Window);
        StopClock();
        if (state == TourState.Connected) AddToProject();
        Window.Show();
        TourCapture.Pump(Window);
        if (state == TourState.Empty) ConnectedFixture.Changed(Window.Controller);
        if (state == TourState.Live) ShowThreeScreens();
        if (Connected)
        {
            ShowTwoPanes();
            // The first pane can already have an automatic save in flight when the second arrives.
            var writer = ((IWindowSnapshotParticipant)Window).SnapshotWriter;
            TourCapture.Until(Window, () => !writer.AutosaveScheduled &&
                Member(writer, "pending") is Task { IsCompletedSuccessfully: true },
                "The connected layout did not finish saving.");
        }
        TourCapture.Pump(Window);
    }

    // The notice history names the time of each notice.
    private void StopClock() => typeof(NoticeLog).GetFields(Members)
        .Single(field => field.FieldType == typeof(TimeProvider)).SetValue(Window.Notices, new StoppedClock());

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    // A session with three screens whose host went away.
    private void ShowThreeScreens()
    {
        SessionInfo[] sessions = [Terminal(1, "powershell"), Terminal(2, "pwsh"), Terminal(3, "cmd")];
        Sessions(sessions);
        foreach (var session in sessions) Show(sessions, session, Text($"{session.Shell} is ready"));
    }

    // One screen with an agent pane that has an account and a shell beside it, on a connected host.
    private void ShowTwoPanes()
    {
        var agent = Terminal(4, "claude");
        var shell = Terminal(5, "pwsh");
        SessionInfo[] sessions = [agent, shell];
        answers = new TourHost(sessions, agent.Id);
        var connection = answers.Connect(Window);
        host = ConnectedFixture.Connect(Window.Controller, connection, "powershell", "pwsh", "cmd");
        Sessions(sessions);
        // The first pane reaches the host before it is saved, as a pane of a real window does.
        var first = Show(sessions, agent, Text("Claude Code", "> Explain the build of this project"),
            pane => leadingHost = ConnectedFixture.Connect(pane.Controller, connection));
        Split = ConnectedFixture.ShowSplit(Window, agent, shell, Text(@"PS C:\code\website> git status"));
        // As in a real window, the panes reach the same host: their terminals are saved as ones of that host.
        splitHost = ConnectedFixture.Connect(Split.Controller, connection);
        Window.Context.Services.SessionProfiles.Replace([new(agent.Id, Computer.Account)]);
        ConnectedFixture.Changed(first.Controller);
        ConnectedFixture.Changed(Split.Controller);
        ConnectedFixture.Changed(Window.Controller);
    }

    // Two projects, so that the session has one to move to.
    internal void DetachEndedPane(Pane pane)
    {
        if (pane != Split) throw new InvalidOperationException("The terminal belongs to another pane.");
        // The host connection is borrowed from the window. An ended pane may dispose its controller immediately.
        TourCapture.Until(Window, () => pane.Controller.Idle, "The ending pane still talks to the host.");
        splitHost?.Dispose();
        splitHost = null;
    }

    private void AddToProject()
    {
        var projects = AL.Desktop.WorkspaceStorage.Projects();
        projects.Create("Website");
        projects.Create("Tools");
        var website = projects.Load().Projects.Single(project => project.Name == "Website");
        projects.Assign(Window.Workspace.Id, website.Id, "Website");
    }

    private static SessionInfo Terminal(int number, string shell) =>
        new(new Guid(number, 0, 0, new byte[8]), shell, 10000 + number, 1, 1, true, false);

    internal static TerminalFrame Text(params string[] lines) => new(0, 80, 24, 0, lines.Length, true, false, false,
        lines.Select((line, row) => new TerminalRun(row, 0, line, 0, 0, TerminalRun.EncodeColorRoles(0,
            TerminalDefaultColor.Foreground, TerminalDefaultColor.Background))).ToArray(), []);

    private void Sessions(SessionInfo[] sessions) =>
        typeof(SessionController).GetProperty("Sessions")!.SetValue(Window.Controller, sessions);

    private Pane Show(SessionInfo[] sessions, SessionInfo session, TerminalFrame frame, Action<Pane>? joins = null)
    {
        ConnectedFixture.Changed(Window.Controller);
        var pane = ConnectedFixture.ShowScreen(Window, session, sessions, frame, joins);
        TourCapture.Pump(Window);
        return pane;
    }

    /// <summary>
    /// Runs every step even when one fails, so that nothing of this view reaches the next one. A failed step is
    /// recorded, which fails the view.
    /// </summary>
    public void Dispose()
    {
        Step(() => { foreach (var owned in Window.OwnedWindows.ToArray()) owned.Close(); });
        Step(AlDialogHost.For(Window).Cancel);
        foreach (var task in Started)
            Step(() =>
            {
                TourCapture.Until(Window, () => task.IsCompleted, "A command of the view did not end.");
                task.GetAwaiter().GetResult();
            });
        // A step can also close a dialog or start a read after the last picture.
        Step(() => TourCapture.Until(Window, () => !ExchangePending, "A shared host request did not end."));
        // The connection belongs to the window: no pane must close it.
        Step(() => leadingHost?.Dispose());
        Step(() => splitHost?.Dispose());
        Step(() =>
        {
            foreach (var pane in ConnectedFixture.State(Window).Views.Values)
                ConnectedFixture.SetCurrent(pane.Controller, null);
        });
        Step(() =>
        {
            Window.Close();
            TourCapture.Until(Window, () => !Window.IsVisible, "The window did not close.");
        });
        // A request that is still on its way when the host goes away would be reported as a lost connection.
        Step(() => TourCapture.Until(Window, () => Window.Controller.Idle, "The window still talks to the host."));
        Step(() => host?.Dispose());
        Step(() => answers?.Dispose());
        Step(() => Window.Context.Services.SessionProfiles.Replace([]));
    }

    private static void Step(Action cleanup)
    {
        try { cleanup(); }
        catch (Exception error) { UiFailureReporter.Record(error, "View tour cleanup"); }
    }
}
