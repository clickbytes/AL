using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Media;

// The contract of a window without a window: each keeps what it was told, and the check says what it answers.

internal sealed class StandInNotices : INotices
{
    private readonly List<(string Text, NoticeSeverity Severity, NoticeAction? Action)> posted = [];

    // Without the thread of an interface a notice can come from any thread.
    internal IReadOnlyList<string> Texts { get { lock (posted) return [.. posted.Select(notice => notice.Text)]; } }
    internal NoticeAction? LastAction => posted[^1].Action;
    internal NoticeSeverity LastSeverity => posted[^1].Severity;

    public void Post(string text, NoticeSeverity severity, NoticeAction? action = null)
    {
        lock (posted) posted.Add((text, severity, action));
    }
}

internal sealed class StandInActivity : IActivity
{
    internal List<string> Begun { get; } = [];
    internal int Running { get; private set; }

    public IDisposable Begin(string message)
    {
        Begun.Add(message);
        Running++;
        return new End(this);
    }

    private sealed class End(StandInActivity owner) : IDisposable
    {
        public void Dispose() => owner.Running--;
    }
}

internal sealed class StandInPicker : IToolPicker
{
    internal string? Title { get; private set; }
    internal string? Initial { get; private set; }
    internal string? Inspected { get; private set; }
    internal IReadOnlyList<ToolChoice> Choices { get; private set; } = [];

    internal Task ChooseAsync(string title) => Choices.Single(choice => choice.Title == title).Run();

    public Task ShowAsync(string title, IReadOnlyList<ToolChoice> choices, Func<bool> current,
        string hint = "Filter…", string? initial = null)
    {
        (Title, Choices, Initial) = (title, choices, initial);
        return Task.CompletedTask;
    }

    public Task InspectAsync(string title, string text, Color? color = null)
    {
        Inspected = text;
        return Task.CompletedTask;
    }
}

internal sealed class StandInActivePane(SessionController controller) : IActivePane
{
    /// <summary>What a capture says from now on.</summary>
    internal bool Current { get; set; } = true;

    public SessionController Controller => controller;
    public TerminalView Terminal => throw new InvalidOperationException("This check has no terminal view.");
    public Func<bool> Capture() => () => Current;
}

/// <summary>Writes down where it was asked to go, in the order of the requests.</summary>
internal sealed class StandInNavigator : INavigator
{
    internal List<string> Steps { get; } = [];
    internal List<Guid> Shown { get; } = [];

    public Task ShowTerminalAsync(Guid sessionId)
    {
        Shown.Add(sessionId);
        return Step($"terminal {sessionId}");
    }

    public Task ShowScreenAsync(Guid? screen) => Step($"screen {screen}");
    public void ActivatePane(Guid pane) => Step($"activate {pane}");
    public void FocusPane(Guid pane) => Step($"focus {pane}");
    public Task OpenPageAsync(string page) => Step($"page {page}");
    public void LeavePage() => Step("leave page");
    public void RestoreFocus() => Step("restore focus");
    public void BringForward() => Step("forward");

    private Task Step(string step)
    {
        Steps.Add(step);
        return Task.CompletedTask;
    }
}

/// <summary>Starts nothing. It keeps what was asked for and answers with <see cref="Opens"/>.</summary>
internal sealed class StandInOpener : IScreenOpener
{
    internal SessionInfo? Opens { get; set; }
    internal List<(string? Shell, string? Folder)> Shells { get; } = [];
    internal List<PaneStart> Starts { get; } = [];

    public string? Blocker { get; set; }
    public (int Columns, int Rows) StartingGrid => (80, 24);

    public Task<SessionInfo?> OpenShellAsync(string? shell, string? folder)
    {
        Shells.Add((shell, folder));
        return Task.FromResult(Opens);
    }

    public Task<SessionInfo?> OpenAsync(PaneStart start, Action<Pane>? installed = null,
        Action<string>? notStarted = null)
    {
        Starts.Add(start);
        return Task.FromResult(Opens);
    }
}

internal sealed class StandInLayout : ILayoutSaver
{
    internal int Changes { get; private set; }
    public void Changed() => Changes++;
}

internal sealed class StandInRedraw : IRedraw
{
    internal List<string> Asked { get; } = [];
    public void Window() => Asked.Add("window");
    public void Layout() => Asked.Add("layout");
    public void Sessions() => Asked.Add("sessions");
    public void ScreenTabs() => Asked.Add("screen tabs");
    public void Overview() => Asked.Add("overview");
}

internal sealed class StandInCommands : ICommandRunner
{
    internal List<string> Ran { get; } = [];
    public bool Available { get; set; } = true;

    public Task RunAsync(string id, string? variant = null)
    {
        Ran.Add(variant is null ? id : $"{id} {variant}");
        return Task.CompletedTask;
    }
}

internal sealed class StandInLife : IWindowLife
{
    public bool Ending { get; set; }
}

/// <summary>A window that is only its state: screens and layouts without panes that draw.</summary>
internal sealed class StandInWindow(SessionController host) : IOpenWindow, IOpenWindows, IWindowPlace
{
    internal WindowPaneState State { get; } = new();
    internal StandInNavigator Steps { get; } = new();
    internal List<IOpenWindow> Others { get; } = [];

    public WorkspaceContext Workspace { get; } = WorkspaceContext.Create();
    public WorkspaceTabs Screens { get; } = new();
    public IPanes Panes => State;
    public WindowPhases Phases { get; } = new();
    public SessionController Host => host;
    public INavigator Navigator => Steps;
    public IWindowPlace Place => this;
    public WindowParts Parts => throw new InvalidOperationException("This check has no parts of a window.");
    public IOpenWindow Own => this;
    public IReadOnlyList<IOpenWindow> All => [this, .. Others];
    public void Close() => Steps.Steps.Add("close");

    // The place, which it shares with the sessions that the check names.
    internal List<IOpenWindow> Neighbours { get; } = [];
    public IReadOnlyList<IOpenWindow> Sessions => [this, .. Neighbours];
    public bool IsShown { get; set; } = true;
    public Avalonia.Controls.Window ShownWindow => throw new InvalidOperationException("This check has no window.");
    public bool ClosesAll { get; set; }
    public bool CanLeave => Neighbours.Count > 0;
    public void BringForward() => Steps.BringForward();
    public void MoveToOwn() => Steps.Steps.Add("own place");
    public void CloseReplaced() => Steps.Steps.Add("close replaced");

    /// <summary>Adds a screen with one pane for the terminal and gives the IDs of both.</summary>
    internal (Guid Screen, Guid Pane) Add(Guid session)
    {
        var (screen, pane) = (Guid.NewGuid(), new WorkspacePane(Guid.NewGuid(), session));
        if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout))
            throw new InvalidOperationException("One pane is a layout.");
        State.Layouts.Add(screen, layout);
        Screens.Add(screen);
        State.DisplayedScreen ??= screen;
        return (screen, pane.PaneId);
    }
}
