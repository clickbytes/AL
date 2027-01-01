using System.Collections.Concurrent;
using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Workspaces;
using Avalonia.Threading;
using static SubstituteSessionHost;

// What a person sees of screens and panes, whichever pane of a screen it is. The checks drive a window through what a
// person does, against a substitute host, so they do not depend on how the window holds its panes.
internal static partial class PaneKindChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            SelectsBetweenThreeScreens();
            ClosesTheLeftPaneOfASplit();
            KeepsAPaneWhoseProgramFailed();
            ClosesAPaneWhoseProgramEnded();
            MovesTheSecondPane();
            MovesThePaneThatOpenedAScreen();
            SizesThePaneThatIsNotSelected();
            RevivesPanesAfterTheFirstTryFails();
            StartsANewScreenAtTheSizeOfItsPane();
            RestoresAScreenIntoAWindow();
            RegainsALostHost();
            SharesATerminalBetweenTwoWindows();
            ShowsHomeWithoutAScreen();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS panes select, close, end, move, restore, reconnect, share a terminal and leave Home");
    }

    private static void SelectsBetweenThreeScreens()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var terminals = new[] { shared.Terminals.Add(true), shared.Terminals.Add(true), shared.Terminals.Add(true) };
        foreach (var terminal in terminals) open.Select(terminal);
        Require(open.Screens == 3, "Three terminals did not get three screens.");
        foreach (var terminal in new[] { terminals[0], terminals[1], terminals[2], terminals[0] })
        {
            open.Select(terminal);
            Require(open.Displayed == open.ScreenOf(terminal.Id), "Selecting a terminal did not show its screen.");
            open.Until(() => open.Surface.IsFocused, "The selected terminal did not get the keyboard.");
        }
        open.Do(open.Invoke("SelectViewAsync", (Guid?)open.ScreenOf(terminals[1].Id)));
        open.Until(() => open.Shows(terminals[1].Id) && open.Active.CanWrite, "Selecting a screen tab did not show it.");
        Require(open.Screens == 3, "Selecting changed the number of screens.");
    }

    private static void ClosesTheLeftPaneOfASplit()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var firstPane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Do(open.Window.ClosePaneAsync(screen, firstPane));
        open.Until(() => open.Shows(second) && open.Active.CanWrite, "The other pane was not selected after a close.");
        Require(open.Screens == 1 && open.Panes(screen) == 1, "Closing the first pane did not leave the other alone.");
        open.Until(() => open.Surface.IsFocused, "The remaining pane did not get the keyboard.");
        Require(!shared.Terminals.Running(first.Id) && shared.Terminals.Running(second),
            "Closing the first pane ended the wrong terminal.");
    }

    private static void KeepsAPaneWhoseProgramFailed()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var pane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Activate(pane);
        open.Until(() => open.Shows(first.Id), "The first pane was not selected.");
        shared.Terminals.Exit(first.Id, 3);
        open.Until(() => open.Ended(pane)?.Contains("code 3", StringComparison.Ordinal) == true,
            "A program that failed did not leave its pane with the reason.");
        Require(open.Screens == 1 && open.Panes(screen) == 2 && shared.Terminals.Running(second),
            "A failed program took more than its own terminal.");
    }

    private static void ClosesAPaneWhoseProgramEnded()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        open.Select(first);
        var screen = open.ScreenOf(first.Id);
        var pane = open.PaneOf(first.Id);
        var second = open.Split();
        open.Activate(pane);
        open.Until(() => open.Shows(first.Id), "The first pane was not selected.");
        shared.Terminals.Exit(first.Id);
        open.Until(() => open.Screens == 1 && open.Panes(screen) == 1 && open.Shows(second),
            "A program that ended well did not close its pane.");
    }

    private static void MovesTheSecondPane()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(false);
        var third = shared.Terminals.Add(false);
        open.Select(third);
        var other = open.ScreenOf(third.Id);
        open.Select(first);
        var home = open.ScreenOf(first.Id);
        var second = open.Split();
        open.Do(open.ActiveHandle().MoveAsync(new(other, InNewWindow: false)));
        open.Until(() => open.Screens == 2 && open.Displayed == other && open.Panes(other) == 2 && open.Shows(second) &&
            open.Active.CanWrite, "The pane did not join the other screen with its writer.");
        Require(open.Panes(home) == 1 && open.ScreenOf(first.Id) == home, "The source screen lost its other pane.");
        open.Do(open.ActiveHandle().MoveAsync(PaneDestination.NewScreen));
        open.Until(() => open.Screens == 3 && open.Displayed == open.ScreenOf(second) && open.Shows(second),
            "The moved pane did not get a screen of its own.");
        Require(shared.Terminals.Running(first.Id) && shared.Terminals.Running(second) &&
            shared.Terminals.Running(third.Id), "A move ended a terminal.");
    }

    private static void RestoresAScreenIntoAWindow()
    {
        using var shared = new Shared();
        var first = shared.Terminals.Add(true);
        WorkspaceTabSnapshot tab;
        Guid second;
        using (var source = new PaneWindow(shared))
        {
            source.Select(first);
            second = source.Split();
            tab = source.Window.CaptureMainWindow()!.Tabs.Single();
        }
        using var open = new PaneWindow(shared);
        open.Restore(tab);
        open.Until(() => open.Screens == 1 && open.Shows(second) && open.Active.CanWrite,
            "A restored screen did not select and control its saved pane.");
        var restored = open.Window.CaptureMainWindow()!.Tabs.Single().Root.EnumeratePanes()
            .Select(pane => pane.Session!.SessionId).ToHashSet();
        Require(restored.SetEquals([first.Id, second]), "A restored screen does not save the same terminals.");
        open.Activate(open.PaneOf(first.Id));
        open.Until(() => open.Shows(first.Id), "The first restored pane could not be selected.");
    }

    private static void RegainsALostHost()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        var first = shared.Terminals.Add(true);
        var third = shared.Terminals.Add(true);
        open.Select(first);
        var second = open.Split();
        open.Select(third);
        open.Lose();
        foreach (var terminal in new[] { third.Id, first.Id, second })
        {
            open.Do(open.Window.Controller.RefreshListAsync());
            // A selection is ignored while the window still reconnects.
            open.Until(() => open.Window.Controller is { Connected: true, Busy: false },
                "The window did not reconnect to the host.");
            open.Do(open.Invoke("SelectAsync", (Guid?)terminal));
            open.Activate(open.PaneOf(terminal));
            open.Until(() => open.Shows(terminal) && open.Active.CanWrite,
                "A terminal did not come back after the host was lost.");
        }
        Require(open.Screens == 2, "Losing the host changed the screens.");
    }

    private static void SharesATerminalBetweenTwoWindows()
    {
        using var shared = new Shared();
        using var left = new PaneWindow(shared);
        var terminal = shared.Terminals.Add(true);
        left.Select(terminal);
        using var right = new PaneWindow(shared);
        right.Do(right.Window.Controller.RefreshListAsync());
        right.Do(right.Invoke("SelectAsync", (Guid?)terminal.Id));
        right.Until(() => right.Shows(terminal.Id) && !right.Active.CanWrite,
            "The second window did not show the terminal read-only.");
        Require(left.Active.CanWrite, "Showing a terminal elsewhere took its writer.");
        right.Do(right.Invoke("TakeAsync"));
        right.Until(() => right.Active.CanWrite, "Take control did not give the writer.");
        left.Until(() => !left.Active.CanWrite, "The first window still writes after another took control.");
    }

    private static void StartsANewScreenAtTheSizeOfItsPane()
    {
        using var shared = new Shared();
        using var open = new PaneWindow(shared);
        open.Do(open.Invoke("NewScreenAsync", "cmd", null));
        open.Until(() => open.Screens == 1 && open.Active.CanWrite && open.Surface.Bounds.Width > 0,
            "A window without a screen did not open one.");
        Require(shared.StartedSize == open.Surface.GridSize,
            $"A terminal started at {shared.StartedSize} and its pane holds {open.Surface.GridSize}.");
    }

    private static void ShowsHomeWithoutAScreen()
    {
        using var shared = new Shared();
        var terminal = shared.Terminals.Add(true);
        using var open = new PaneWindow(shared);
        open.Window.ShowsHomeWithoutScreen = true;
        open.Invoke("QueueHome");
        open.Until(() => open.Page == WorkspaceToolHost.HomePage, "A window without a screen did not show Home.");
        open.Select(terminal);
        open.Until(() => open.Page is null, "Home stayed over the first screen.");
        open.Do(open.Window.ClosePaneAsync(open.ScreenOf(terminal.Id), open.PaneOf(terminal.Id)));
        open.Until(() => open.Screens == 0 && open.Page == WorkspaceToolHost.HomePage,
            "Closing the last pane did not lead to Home.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>One substitute host and its terminals, for one or two windows.</summary>
    private sealed class Shared : IDisposable
    {
        private volatile bool sentNothing;

        internal Shared() => Host = new() { Answers = AnswerAsync, Left = client => Terminals.ReleaseWritersOf(client) };

        internal SubstituteTerminals Terminals { get; } = new();
        internal (int Columns, int Rows)? StartedSize { get; private set; }
        /// <summary>The size that each terminal was told last.</summary>
        internal ConcurrentDictionary<Guid, (int Columns, int Rows)> Sizes { get; } = new();
        internal SubstituteSessionHost Host { get; }

        private async Task<Reply?> AnswerAsync(Request request, Reply reply)
        {
            // A pane that is hidden must not tell its terminal that it has no size.
            if (request.Op == "resize" && (request.Columns <= 0 || request.Rows <= 0)) sentNothing = true;
            if (request.Op == "resize") Sizes[request.Session] = (request.Columns, request.Rows);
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
            Require(!sentNothing, "A terminal was given an empty size.");
        }
    }

    private sealed partial class PaneWindow : IDisposable
    {
        private readonly Shared shared;

        internal PaneWindow(Shared shared)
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
    }
}
