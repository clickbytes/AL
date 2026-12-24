using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.VisualTree;

/// <summary>A new window in one of the three states of the tour, and what it takes to close it again.</summary>
internal sealed partial class TourStage : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly TourState state;
    private IDisposable? host;
    private WorkspacePaneView? split;
    private TourHost? answers;

    // The identifier of a session can show in a view, so it is the same in every run.
    internal TerminalWindow Window { get; } =
        new(diagnostic: true, new WorkspaceContext(new Guid(0x0a1, 0, 0, new byte[8]))) { Width = 1200, Height = 760 };

    /// <summary>The window that is drawn: an owned window when the view opened one.</summary>
    internal Window Surface => Window.OwnedWindows.LastOrDefault(owned => owned.IsVisible) ?? Window;

    private TourStage(TourState state) => this.state = state;

    internal static TourStage Open(TourState state, TourComputer computer)
    {
        // Every view starts without the sessions, layouts and projects that the views before it saved.
        RunData.RemoveWorkspaces();
        var stage = new TourStage(state);
        computer.Isolate(stage.Window);
        if (state == TourState.Connected) AddToProject(stage.Window);
        stage.Window.Show();
        TourCapture.Pump(stage.Window);
        if (state == TourState.Live) stage.ShowThreeScreens();
        if (state == TourState.Connected) stage.ShowTwoPanes(computer);
        TourCapture.Pump(stage.Window);
        return stage;
    }

    // A session with three screens whose host went away.
    private void ShowThreeScreens()
    {
        SessionInfo[] sessions = [Terminal(1, "powershell"), Terminal(2, "pwsh"), Terminal(3, "cmd")];
        // With no host, a resize of the attached terminal fails when its delay ends, and only a slow view would say so.
        ((IDisposable)typeof(TerminalWindow).GetField("resize", Members)!.GetValue(Window)!).Dispose();
        Sessions(sessions);
        foreach (var session in sessions) Attach(sessions, session, Text($"{session.Shell} is ready"));
        ConnectedFixture.Changed(Window.Controller);
    }

    // One screen with an agent pane that has an account and a shell beside it, on a connected host.
    private void ShowTwoPanes(TourComputer computer)
    {
        var agent = Terminal(4, "claude");
        var shell = Terminal(5, "pwsh");
        SessionInfo[] sessions = [agent, shell];
        answers = new TourHost(sessions);
        host = ConnectedFixture.Connect(Window.Controller, answers.Connect(Window), "powershell", "pwsh", "cmd");
        Sessions(sessions);
        Attach(sessions, agent, Text("Claude Code", "> Explain the build of this project"));
        split = ConnectedFixture.ShowSplit(Window, agent, shell, Text(@"PS C:\code\website> git status"));
        AgentSessionProfiles.Shared.Replace([new(agent.Id, computer.Account)]);
        // The stand-in attachment raises no event of its own, a message does.
        ConnectedFixture.Changed(split.Controller);
        ConnectedFixture.Changed(Window.Controller);
    }

    // Two projects, so that the session has one to move to.
    private static void AddToProject(TerminalWindow window)
    {
        var projects = AL.Desktop.WorkspaceStorage.Projects();
        projects.Create("Website");
        projects.Create("Tools");
        var website = projects.Load().Projects.Single(project => project.Name == "Website");
        projects.Assign(window.Workspace.Id, website.Id, "Website");
    }

    private static SessionInfo Terminal(int number, string shell) =>
        new(new Guid(number, 0, 0, new byte[8]), shell, 10000 + number, 1, 1, true, false);

    private static TerminalFrame Text(params string[] lines) => new(0, 80, 24, 0, lines.Length, true, false, false,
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

    /// <summary>A view still reads the host or the saved sessions, so it does not show its result yet.</summary>
    internal bool Loading => Member(Member(Window, "samples")!, "latest") is ResourceViewState { Busy: true } ||
        Surface is BudgetWindow budgets && (bool)Member(budgets, "busy")!;

    private static object? Member(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner);

    private T Field<T>(string name) => (T)typeof(TerminalWindow).GetField(name, Members)!.GetValue(Window)!;

    private T Find<T>(Func<T, bool> match) where T : Control =>
        Window.GetVisualDescendants().OfType<T>().FirstOrDefault(match)
        ?? throw new InvalidOperationException($"No {typeof(T).Name} for this view.");

    public void Dispose()
    {
        foreach (var owned in Window.OwnedWindows.ToArray()) owned.Close();
        AlDialogHost.For(Window).Cancel();
        TourCapture.Pump(Window);
        if (state != TourState.Empty)
        {
            if (split is not null) ConnectedFixture.SetCurrent(split.Controller, null);
            ConnectedFixture.SetCurrent(Window.Controller, null);
        }
        host?.Dispose();
        answers?.Dispose();
        AgentSessionProfiles.Shared.Replace([]);
        Window.Close();
        TourCapture.Until(Window, () => !Window.IsVisible, "The window did not close.");
    }
}
