using AL.Session.Contracts;

namespace AL.Desktop;

// Keep the tentative pane private until its connection and the place that it is meant for have both been checked.
internal sealed class PaneLaunch : IAsyncDisposable
{
    private readonly WorkspaceLayout? source;
    private readonly Func<WorkspacePane, WorkspaceLayout?> place;
    private readonly Guid generation;
    private readonly PaneStart start;
    private readonly Func<SessionController>? open;
    private Pane? staged;

    private PaneLaunch(WorkspaceLayout? source, Func<WorkspacePane, WorkspaceLayout?> place, Guid generation,
        PaneStart start, Func<SessionController>? open)
    {
        this.source = source;
        this.place = place;
        this.generation = generation;
        this.start = start;
        this.open = open;
    }

    /// <summary>A new pane beside the active pane of a screen.</summary>
    internal static PaneLaunch Beside(WorkspaceLayout source, WorkspaceAxis axis, Guid generation, PaneStart start,
        Func<SessionController>? open = null) => new(source,
        leaf => source.TrySplit(source.ActivePaneId, leaf, Guid.NewGuid(), axis, 50, out var next) ? next : null,
        generation, start, open);

    /// <summary>The only pane of a new screen.</summary>
    internal static PaneLaunch Alone(Guid generation, PaneStart start, Func<SessionController>? open = null) =>
        new(null, leaf => WorkspaceLayout.TryRestore(leaf, leaf.PaneId, out var only) ? only : null,
            generation, start, open);

    /// <summary>The terminal that the start gave.</summary>
    internal SessionInfo? Created { get; private set; }

    /// <summary>The terminal of the new pane when it ended before the pane could show it.</summary>
    internal (SessionInfo Session, SessionEnd End)? Ended { get; private set; }

    /// <param name="notStarted">Takes what the host said when nothing was started. Without it that is reported.</param>
    internal async Task<WorkspaceLayout?> PrepareAsync(Func<bool> current,
        Func<WorkspacePane, Pane> createView, Action<string> report, SessionReport said,
        Action<string>? notStarted = null)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        using var reports = new ForwardedReports(creator, said);
        await creator.StartAsync();
        // A host that refused the connection says why, which is not that something changed.
        if (!creator.Connected)
        {
            report(creator.Message);
            return null;
        }
        if (creator.Generation != generation || !current())
        {
            report("The screen or its session host changed. Nothing was started.");
            return null;
        }
        if (await start.Create(creator, current) is not { } created)
        {
            (notStarted ?? report)(creator.Message);
            return null;
        }
        Created = created;
        if (!start.ClosesUnplaced) await creator.DetachAsync();
        bool prepared = false;
        try
        {
            var leaf = new WorkspacePane(Guid.NewGuid(), created.Id);
            if (current() && place(leaf) is { } next)
            {
                staged = createView(leaf);
                await staged.ConnectAsync();
                if (staged.Refusal is { } refused)
                {
                    report(refused);
                    return null;
                }
                if (current() && staged.Controller.Generation == generation &&
                    staged.Controller.Current is { Exited: false } attached && attached.Id == created.Id)
                {
                    if (start.ClosesUnplaced) await creator.DetachAsync();
                    prepared = true;
                    return next;
                }
                // A program can end at any moment. The new pane then shows how.
                if (current() && await creator.ReadEndAsync(created.Id) is { } end)
                {
                    Ended = (created, end);
                    prepared = true;
                    return next;
                }
            }
            report(start.Unplaced);
            return null;
        }
        finally
        {
            if (!prepared)
            {
                if (staged is { } view)
                {
                    staged = null;
                    await view.DisposeAsync();
                }
                if (start.ClosesUnplaced && creator.Current is { CanWrite: true, Exited: false } active && active.Id == created.Id)
                    await creator.CloseAsync(active.Id, active.Epoch);
            }
        }
    }

    internal Pane? Install(WindowPaneState state, WorkspaceLayout next,
        Action<WorkspacePane, Pane> configure)
    {
        if (staged is not { } view || source is not null && state.ActiveLayout != source ||
            view.PaneId != next.ActivePaneId ||
            next.Panes.SingleOrDefault(pane => pane.PaneId == view.PaneId) is not { } leaf) return null;
        if (Ended is { } ended)
        {
            if (leaf.SessionId != ended.Session.Id) return null;
        }
        else if (view.Controller.Generation != generation || view.Controller.Current is not { Exited: false } attached ||
            leaf.SessionId != attached.Id) return null;
        configure(leaf, view);
        state.Views.Add(leaf.PaneId, view);
        staged = null;
        return view;
    }

    public async ValueTask DisposeAsync()
    {
        if (staged is not { } view) return;
        staged = null;
        try
        {
            if (start.ClosesUnplaced && Ended is null)
            {
                await view.Controller.ClaimIfFreeAsync();
                if (view.Controller.Current is { CanWrite: true, Exited: false } active)
                    await view.Controller.CloseAsync(active.Id, active.Epoch);
            }
        }
        finally { await view.DisposeAsync(); }
    }
}
