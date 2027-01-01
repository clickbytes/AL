using System.Collections.Concurrent;
using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;
using static SubstituteSessionHost;

/// <summary>One substitute host and its terminals, for one or two windows.</summary>
internal sealed class PaneHost : IDisposable
{
    /// <summary>Runs checks with the dispatcher of Avalonia behind every await.</summary>
    internal static void InUiContext(Action checks)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try { checks(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private volatile bool sentNothing;
    private readonly ConcurrentDictionary<(Guid, Guid), TaskCompletionSource> leaving = new();

    internal PaneHost() => Host = new() { Answers = AnswerAsync, Left = Leave };

    internal SubstituteTerminals Terminals { get; } = new();
    /// <summary>The real host may answer a read of a terminal that is being left before the leaving itself.</summary>
    internal bool RefusesReadsWhileLeaving { get; init; }
    /// <summary>The real host notices a closed connection in its own time.</summary>
    internal bool NoticesAClosedConnectionLate { get; init; }
    private TaskCompletionSource? late;
    /// <summary>
    /// The next list arrives a second after it was asked for, with what was true then. Ends when it was asked for.
    /// </summary>
    internal Task AnswerNextListLate() =>
        (late = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    /// <summary>A pane that is told to leave this terminal stays busy until <see cref="Release"/> ends.</summary>
    internal static Guid Held { get; } = Guid.NewGuid();
    internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal (int Columns, int Rows)? StartedSize { get; private set; }
    /// <summary>The size that each terminal was told last.</summary>
    internal ConcurrentDictionary<Guid, (int Columns, int Rows)> Sizes { get; } = new();
    internal SubstituteSessionHost Host { get; }
    /// <summary>How often each connection asked for the list of sessions.</summary>
    internal ConcurrentDictionary<Guid, int> Lists { get; } = new();

    private void Leave(Guid client)
    {
        if (!NoticesAClosedConnectionLate) Terminals.ReleaseWritersOf(client);
        else _ = Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ => Terminals.ReleaseWritersOf(client));
    }

    private async Task<Reply?> AnswerAsync(Request request, Reply reply)
    {
        // A pane that is hidden must not tell its terminal that it has no size.
        if (request.Op == "resize" && (request.Columns <= 0 || request.Rows <= 0)) sentNothing = true;
        if (request.Op == "resize") Sizes[request.Session] = (request.Columns, request.Rows);
        if (request.Op == "list") Lists.AddOrUpdate(request.Client, 1, (_, count) => count + 1);
        if (request.Op == "list" && Interlocked.Exchange(ref late, null) is { } asked)
        {
            var then = await Terminals.AnswerAsync(request, reply);
            asked.SetResult();
            await Task.Delay(1000);
            return then;
        }
        var left = (request.Client, request.Session);
        if (request.Op == "read" && leaving.TryGetValue(left, out var refused))
        {
            refused.TrySetResult();
            return reply with { Error = SessionErrorCodes.NotAttached };
        }
        if (request.Op == "detach" && RefusesReadsWhileLeaving)
        {
            var gate = leaving[left] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            // A connection that does not read this terminal is not waited for.
            if (await Task.WhenAny(gate.Task, Task.Delay(500)) == gate.Task) await Task.Delay(100);
        }
        if (request.Op == "detach" && request.Session == Held)
        {
            await Release.Task;
            return reply;
        }
        // Taking control frees the lease first, which moves its epoch on by one.
        if (request.Op == "take")
        {
            Terminals.ReleaseWriter(request.Session);
            request = request with { Op = "claim", Epoch = request.Epoch + 1 };
        }
        if (request.Op != "create") return await Terminals.AnswerAsync(request, reply);
        StartedSize = (request.Columns, request.Rows);
        // A new terminal belongs to the connection that started it.
        var created = Terminals.Add(true);
        return await Terminals.AnswerAsync(request with { Op = "claim", Session = created.Id, Epoch = created.Epoch },
            reply);
    }

    public void Dispose()
    {
        Host.Dispose();
        if (sentNothing) throw new InvalidOperationException("A terminal was given an empty size.");
    }
}

internal sealed class PaneWindow : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static readonly ConnectionProfile Server = new(Guid.NewGuid(), "Build box", ConnectionProtocol.Ssh,
        "build.example", null, null);
    private readonly PaneHost shared;

    internal PaneWindow(PaneHost shared)
    {
        this.shared = shared;
        Window = new(diagnostic: true) { Width = 900, Height = 580 };
        Window.OpenTerminalWindows = () => [];
        Window.PaneConnecting = controller => shared.Host.Serve(controller);
        Window.Show();
        shared.Host.Serve(Window.Controller);
        Do(Window.Controller.StartAsync());
    }

    internal TerminalWindow Window { get; }
    private WindowPaneState State => Read<WindowPaneState>("paneState");
    internal SessionController Active => Read<SessionController>("ActiveController");
    internal TerminalView Surface => Read<TerminalView>("ActiveTerminal");
    internal Guid? Displayed => State.DisplayedScreen;
    internal int Screens => Read<WorkspaceTabs>("tabs").Views.Count;
    internal string? Page => Read<WorkspaceToolHost>("tools").Current;

    internal int Panes(Guid screen) => State.Layouts[screen].Panes.Count;

    internal bool Shows(Guid session) => Active.Current?.Id == session;

    internal Guid ScreenOf(Guid session) => State.Layouts
        .Single(pair => pair.Value.Panes.Any(leaf => leaf.SessionId == session)).Key;

    internal Guid PaneOf(Guid session) => State.Layouts.Values.SelectMany(layout => layout.Panes)
        .Single(leaf => leaf.SessionId == session).PaneId;

    internal string? Ended(Guid pane) => State.Views.TryGetValue(pane, out var view) ? view.EndedText : null;

    private T Read<T>(string name) => (T)(typeof(TerminalWindow).GetField(name, Members) is { } field
        ? field.GetValue(Window)
        : typeof(TerminalWindow).GetProperty(name, Members)!.GetValue(Window))!;

    internal Task Invoke(string method, params object?[] arguments) =>
        typeof(TerminalWindow).GetMethod(method, Members)!.Invoke(Window, arguments) as Task ?? Task.CompletedTask;

    internal void Do(Task task)
    {
        Wait(task);
        Dispatcher.UIThread.RunJobs();
        RequireUnattached();
    }

    // The window's own connection only looks after the host. A pane holds each terminal.
    private void RequireUnattached() => Require(Window.Controller.Current is null,
        "The window's own connection is attached to a terminal.");

    internal void Until(Func<bool> done, string what)
    {
        try
        {
            WaitUntil(done, what);
            RequireUnattached();
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"{what} Screens {Screens}, notices: " +
                string.Join(" | ", Window.Notices.History.Select(notice => $"{notice.Severity} {notice.Text}")));
        }
    }

    /// <summary>Selects a terminal, as Explorer does, and waits until this window controls it.</summary>
    internal void Select(SessionInfo terminal)
    {
        Do(Window.Controller.RefreshListAsync());
        Until(() => Window.Controller.Sessions.Any(listed => listed.Id == terminal.Id), "A terminal was not listed.");
        Do(Invoke("SelectAsync", (Guid?)terminal.Id));
        Until(() => Shows(terminal.Id) && Active.CanWrite && Active.Frame is not null,
            "A selected terminal was not shown.");
    }

    /// <summary>Splits the active pane to the right and returns the terminal of the new pane.</summary>
    internal Guid Split()
    {
        var screen = Displayed!.Value;
        var before = Panes(screen);
        Do(Invoke("SplitWorkspaceAsync", WorkspaceAxis.Horizontal));
        Until(() => Panes(screen) == before + 1 && Active.CanWrite && Active.Frame is not null,
            "A split did not add a pane.");
        return Active.Current!.Id;
    }

    internal void Activate(Guid pane)
    {
        Invoke("ActivateWorkspacePane", pane);
        Dispatcher.UIThread.RunJobs();
    }

    internal IPaneHandle ActiveHandle() =>
        (IPaneHandle)typeof(TerminalWindow).GetMethod("ActivePaneHandle", Members)!.Invoke(Window, [])!;

    /// <summary>Installs a saved screen and connects its panes, as opening a saved layout does.</summary>
    internal void Restore(WorkspaceTabSnapshot tab)
    {
        IReadOnlyList<WorkspacePaneRestore> plans = tab.Root.EnumeratePanes().Select(pane =>
            new WorkspacePaneRestore(pane.Id, pane.ProfileId, WorkspaceRestoreStatus.AttachAvailable, pane.Session))
            .ToArray();
        var staging = Invoke("CreateRestoredScreenAsync", tab, plans, true);
        Do(staging);
        var staged = (PendingRestoredScreen)staging.GetType().GetProperty("Result")!.GetValue(staging)!;
        foreach (var pane in staged.Panes.Values) shared.Host.Serve(pane.View.Controller);
        typeof(TerminalWindow).GetMethod("InstallRestoredScreen", Members)!.Invoke(Window, [staged]);
        Do(Invoke("SelectViewAsync", (Guid?)staged.ViewId));
        Do(Invoke("AttachRestoredScreenAsync", staged, false, null));
        Do(TerminalWindow.RestoreControlAsync([Window], resume: false));
    }

    /// <summary>Loses every connection of the window, as a host that stops answering does.</summary>
    internal void Lose() => Lose([.. State.Views.Values.Select(view => view.Controller)
        .Where(pane => pane.Connected).Prepend(Window.Controller)]);

    /// <summary>Loses these connections. Each tries once to come back, which a host may refuse.</summary>
    internal void Lose(params SessionController[] lost)
    {
        foreach (var controller in lost)
        {
            UiFailureReporter.Ledger.Expect("Session connection", typeof(IOException));
            if (shared.Host.Refusal is not null)
                UiFailureReporter.Ledger.Expect("Session reconnect", typeof(SessionProtocolException));
            Do(controller.DevSimulateLossAsync());
        }
    }

    public void Dispose()
    {
        var closed = false;
        Window.Closed += (_, _) => closed = true;
        Window.Close();
        Until(() => closed, "The window did not close.");
    }

    /// <summary>A window that another one opened, which reaches the same host already.</summary>
    internal PaneWindow(PaneHost shared, TerminalWindow opened)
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

    internal Pane View(Guid terminal) => State.Views[PaneOf(terminal)];

    internal SessionExtensionBinding? ExtensionTarget() => (SessionExtensionBinding?)typeof(TerminalWindow)
        .GetMethod("CaptureActiveTarget", Members)!.Invoke(Window, []);

    internal bool Writes(Guid terminal) =>
        View(terminal).Controller is { CanWrite: true, Current: { } live } && live.Id == terminal;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
