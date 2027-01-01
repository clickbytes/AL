using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Threading;
using static SubstituteSessionHost;

internal static class LiveRestoreChecks
{
    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            CaptureTransitions();
            RestoredCopies();
            ReleaseDuringClaim();
            Reconnect();
            FrozenDispatcher();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS live restore selects one writer, respects other windows, retries releases and saves with a stalled UI");
    }

    private static void CaptureTransitions()
    {
        var terminals = new SubstituteTerminals();
        var session = terminals.Add(false);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = new SubstituteSessionHost
        {
            Answers = async (request, reply) =>
            {
                if (request.Op == "claim") await release.Task;
                return await terminals.AnswerAsync(request, reply);
            }
        };
        var controller = Attach(host, session);
        var claim = controller.ClaimIfFreeAsync();
        try
        {
            Require(controller.Busy && PaneHeader.PendingRole(controller) == "Checking control…" &&
                !controller.CanWrite, "An outstanding claim looked ready or like a final observation.");
        }
        finally { release.SetResult(); }
        Wait(claim);
        Require(PaneHeader.PendingRole(controller) is null && controller.CanWrite,
            "The pending control label outlived its request.");
        var observer = Attach(host, session);
        var unavailable = new SessionController();
        var outcome = RestoreOutcome.Inspect([controller, observer, unavailable]);
        Require(outcome == new RestoreOutcome(1, 1, 0, 1) && outcome.Severity == NoticeSeverity.Information &&
            outcome.Describe(true).Contains("1 read-only") && outcome.Describe(true).Contains("1 unavailable"),
            "A partial restore was reported as fully ready.");
        Wait(unavailable.DisposeAsync().AsTask());
    }

    private static SessionController Attach(SubstituteSessionHost host, SessionInfo session)
    {
        var controller = new SessionController();
        host.Serve(controller);
        Wait(controller.StartAsync());
        Wait(controller.AttachAsync(session.Id));
        return controller;
    }

    private static void RestoredCopies()
    {
        var terminals = new SubstituteTerminals();
        var free = terminals.Add(false);
        var busy = terminals.Add(false);
        terminals.GiveToAnotherWindow(busy.Id);
        using var host = new SubstituteSessionHost { Answers = terminals.AnswerAsync };
        var other = Attach(host, free);
        var active = Attach(host, free);
        var observing = Attach(host, busy);
        Wait(RestoredControl.ClaimAsync([(other, false), (active, true), (observing, true)]));
        Require(active.CanWrite && !other.CanWrite && !observing.CanWrite, "Wrong restored writer.");
        Require(terminals.Asked.Count(item => item == ("claim", free.Id)) == 1, "Duplicate copies raced for a writer.");
        terminals.ReleaseWriter(busy.Id);
        WaitUntil(() => observing.CanWrite, "The old window disconnected but input stayed read-only.");
        terminals.GiveToAnotherWindow(free.Id);
        WaitUntil(() => !active.CanWrite, "An explicit takeover was ignored.");
        terminals.ReleaseWriter(free.Id);
        WaitUntil(() => active.Current?.Epoch == 4, "The release was not seen.");
        Require(!active.CanWrite && !other.CanWrite && !terminals.HasWriter(free.Id), "A later handoff was reversed.");
        Require(!terminals.Asked.Any(item => item.Op == "take"), "Restore forced a takeover.");
    }

    private static void ReleaseDuringClaim()
    {
        var terminals = new SubstituteTerminals();
        var session = terminals.Add(false);
        terminals.GiveToAnotherWindow(session.Id);
        var claims = 0;
        using var host = new SubstituteSessionHost();
        host.Answers = (request, reply) =>
        {
            if (request.Op == "claim" && Interlocked.Increment(ref claims) == 1)
                terminals.ReleaseWriter(session.Id);
            return terminals.AnswerAsync(request, reply);
        };
        var controller = Attach(host, session);
        Wait(RestoredControl.ClaimAsync([(controller, true)]));
        Require(controller.CanWrite && claims == 2, "A stale claim did not refresh the lease once.");
    }

    private static void Reconnect()
    {
        var terminals = new SubstituteTerminals();
        var session = terminals.Add(false);
        using var host = new SubstituteSessionHost { Answers = terminals.AnswerAsync };
        var controller = Attach(host, session);
        Wait(controller.ClaimIfFreeAsync());
        var first = controller.Current!;
        Require(controller.CanWrite, "Writer setup failed.");
        void DropConnection()
        {
            UiFailureReporter.Ledger.Expect("Session connection", typeof(IOException));
            Wait(controller.DevSimulateLossAsync());
        }
        var reconnecting = false;
        controller.Changed += () => reconnecting |= PaneHeader.PendingRole(controller) == "Reconnecting…";
        terminals.ReleaseWriter(session.Id);
        DropConnection();
        Require(reconnecting && !controller.Reconnecting, "The connection loss did not show a bounded reconnect phase.");
        Require(controller.CanWrite && controller.Current!.ProcessId == first.ProcessId && controller.Current.Epoch > first.Epoch,
            "The same running process did not receive a fresh writer lease.");
        terminals.GiveToAnotherWindow(session.Id);
        DropConnection();
        WaitUntil(() => controller.Frame is not null, "Observer lost its screen after reconnect.");
        Require(!controller.CanWrite && terminals.HasWriter(session.Id), "Reconnect evicted a different writer.");

        using var replacement = new SubstituteSessionHost { Answers = terminals.AnswerAsync };
        SubstituteSessionHost.Replace(controller, replacement.OpenAsync);
        var generation = controller.Generation;
        DropConnection();
        Require(controller.Generation != generation && controller.Current is null,
            "A different host reused the attachment.");
        Require(!terminals.Asked.Any(item => item.Op is "write" or "take"), "Reconnect replayed input or took control.");
    }

    private static void FrozenDispatcher()
    {
        var window = new SavedWindow();
        var writer = new WindowSnapshotWriter(window, () => Task.CompletedTask);
        Exception? error = null;
        writer.ConfigureAutosave(failure => error = failure);
        var store = WorkspaceStorage.Open();
        WorkspaceWindowMode? Stored() => store.Latest(window.Workspace.Id)?.Windows.Single().Mode;
        writer.MarkDirty();
        WaitUntil(() => Stored() == WorkspaceWindowMode.Normal, "The initial layout was not saved.");
        window.Mode = WorkspaceWindowMode.Maximized;
        writer.MarkDirty();
        Dispatcher.UIThread.RunJobs();
        window.Mode = WorkspaceWindowMode.FullScreen;
        writer.MarkDirty();
        Dispatcher.UIThread.RunJobs();
        Require(window.Captures == 3, "The dispatcher did not prepare a layout after each edit.");
        window.Mode = WorkspaceWindowMode.Normal;

        // No dispatcher pump and no close. Only the detached layout can reach the database.
        var limit = DateTime.UtcNow + CheckLimits.Hang;
        while (Stored() != WorkspaceWindowMode.FullScreen && DateTime.UtcNow < limit) Thread.Sleep(50);
        Require(Stored() == WorkspaceWindowMode.FullScreen && store.List(window.Workspace.Id, 10).Count == 2,
            "The latest complete layout did not reach disk during the stall.");
        Dispatcher.UIThread.RunJobs();
        Require(error is null && !writer.StopAutosave(), "The background save was not acknowledged.");
    }

    private sealed class SavedWindow : IWorkspaceWindow
    {
        private readonly WorkspacePaneSnapshot pane = new(Guid.NewGuid(), "cmd");
        private readonly Guid id = Guid.NewGuid(), screen = Guid.NewGuid();
        public WorkspaceContext Workspace { get; } = new(Guid.NewGuid(), () => []);
        public bool IsChangingLayout => false;
        public bool IsClosing => false;
        internal WorkspaceWindowMode Mode;
        internal int Captures;
        public WorkspaceWindowSnapshot CaptureWindow()
        {
            Dispatcher.UIThread.VerifyAccess();
            Captures++;
            return new(id, Mode, "Carbon", screen, [new(screen, pane.Id, pane)]);
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
