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
    private (Window Window, IDisposable Host)? other;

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

    internal TourComputer Computer { get; }
    internal TerminalWindow Window { get; }
    internal WorkspacePaneView? Split { get; private set; }

    /// <summary>Tasks that a step started and that end when the view closes.</summary>
    internal List<Task> Started { get; } = [];

    /// <summary>
    /// The window that a picture shows: one beside the terminal window, a dialog with a window of its own, or the
    /// terminal window.
    /// </summary>
    internal Window Surface => other?.Window ?? Window.OwnedWindows.LastOrDefault(owned => owned.IsVisible) ?? (Window)Window;

    /// <summary>Takes a window of its own with its host; both close with this scene.</summary>
    internal void Show(Window window, IDisposable itsHost) => other = (window, itsHost);

    /// <summary>A view still reads the host or the saved sessions, so it does not show its result yet.</summary>
    internal bool Loading => Member(Member(Window, "samples")!, "latest") is ResourceViewState { Busy: true } ||
        Surface is BudgetWindow budgets && (bool)Member(budgets, "busy")!;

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
        if (state == TourState.Connected) ShowTwoPanes();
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
        // With no host, a resize of the attached terminal fails when its delay ends, and only a slow view would say so.
        ((IDisposable)Member(Window, "resize")!).Dispose();
        Sessions(sessions);
        foreach (var session in sessions) Attach(sessions, session, Text($"{session.Shell} is ready"));
    }

    // One screen with an agent pane that has an account and a shell beside it, on a connected host.
    private void ShowTwoPanes()
    {
        var agent = Terminal(4, "claude");
        var shell = Terminal(5, "pwsh");
        SessionInfo[] sessions = [agent, shell];
        answers = new TourHost(sessions);
        var connection = answers.Connect(Window);
        host = ConnectedFixture.Connect(Window.Controller, connection, "powershell", "pwsh", "cmd");
        Sessions(sessions);
        Attach(sessions, agent, Text("Claude Code", "> Explain the build of this project"));
        Split = ConnectedFixture.ShowSplit(Window, agent, shell, Text(@"PS C:\code\website> git status"));
        // As in a real window, the second pane reaches the same host: its terminal is saved as one of that host.
        splitHost = ConnectedFixture.Connect(Split.Controller, connection);
        AgentSessionProfiles.Shared.Replace([new(agent.Id, Computer.Account)]);
        ConnectedFixture.Changed(Split.Controller);
        ConnectedFixture.Changed(Window.Controller);
    }

    // Two projects, so that the session has one to move to.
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

    internal static void Set(object owner, string name, object value) =>
        owner.GetType().GetField(name, Members)!.SetValue(owner, value);

    internal static void Invoke(object owner, string name) =>
        owner.GetType().GetMethod(name, Members, Type.EmptyTypes)!.Invoke(owner, null);

    internal static TerminalFrame Text(params string[] lines) => new(0, 80, 24, 0, lines.Length, true, false, false,
        lines.Select((line, row) => new TerminalRun(row, 0, line, 0, 0, TerminalRun.EncodeColorRoles(0,
            TerminalDefaultColor.Foreground, TerminalDefaultColor.Background))).ToArray(), []);

    private void Sessions(SessionInfo[] sessions) =>
        typeof(SessionController).GetProperty("Sessions")!.SetValue(Window.Controller, sessions);

    private void Attach(SessionInfo[] sessions, SessionInfo session, TerminalFrame frame)
    {
        ConnectedFixture.SetCurrent(Window.Controller, session, frame);
        ConnectedFixture.Changed(Window.Controller);
        Window.RefreshInventory(sessions, session, connected: true);
        TourCapture.Pump(Window);
    }

    /// <summary>
    /// Runs every step even when one fails, so that nothing of this view reaches the next one. A failed step is
    /// recorded, which fails the view.
    /// </summary>
    public void Dispose()
    {
        Step(() =>
        {
            if (other is not { } beside) return;
            beside.Window.Close();
            TourCapture.Until(Window, () => !beside.Window.IsVisible, "The second window did not close.");
            beside.Host.Dispose();
        });
        Step(() => { foreach (var owned in Window.OwnedWindows.ToArray()) owned.Close(); });
        Step(AlDialogHost.For(Window).Cancel);
        foreach (var task in Started)
            Step(() =>
            {
                TourCapture.Until(Window, () => task.IsCompleted, "A command of the view did not end.");
                task.GetAwaiter().GetResult();
            });
        // The connection belongs to the window: the second pane must not close it.
        Step(() => splitHost?.Dispose());
        if (state != TourState.Empty)
        {
            Step(() => { if (Split is not null) ConnectedFixture.SetCurrent(Split.Controller, null); });
            Step(() => ConnectedFixture.SetCurrent(Window.Controller, null));
        }
        Step(() =>
        {
            Window.Close();
            TourCapture.Until(Window, () => !Window.IsVisible, "The window did not close.");
        });
        // A request that is still on its way when the host goes away would be reported as a lost connection.
        Step(() => TourCapture.Until(Window, () => Idle(Window.Controller), "The window still talks to the host."));
        Step(() => host?.Dispose());
        Step(() => answers?.Dispose());
        Step(() => AgentSessionProfiles.Shared.Replace([]));
    }

    private static bool Idle(SessionController controller) =>
        ((SemaphoreSlim)Member(controller, "operations")!).CurrentCount == 1;

    private static void Step(Action cleanup)
    {
        try { cleanup(); }
        catch (Exception error) { UiFailureReporter.Record(error, "View tour cleanup"); }
    }
}
