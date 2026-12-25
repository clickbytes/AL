using AL.Session.Contracts;

namespace AL.Desktop;

// Keep the tentative observer private until its connection and the original
// layout have both been checked.
internal sealed class PaneSplitOperation(WorkspaceLayout source, WorkspaceAxis axis, Guid generation,
    PaneSplitStart start, Func<SessionController>? open = null) : IAsyncDisposable
{
    private WorkspacePaneView? staged;

    /// <summary>The terminal of the new pane when it ended before the pane could show it.</summary>
    internal (SessionInfo Session, SessionEnd End)? Ended { get; private set; }

    internal async Task<WorkspaceLayout?> PrepareAsync(Func<bool> current,
        Func<WorkspacePane, WorkspacePaneView> createView, Action<string> report, SessionReport said)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        using var reports = new ForwardedReports(creator, said);
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !current())
        {
            report("The screen or its session host changed. Nothing was started.");
            return null;
        }
        if (await start.Create(creator, current) is not { } created)
        {
            report(creator.Message);
            return null;
        }
        if (!start.ClosesUnplaced) await creator.DetachAsync();
        bool prepared = false;
        try
        {
            var leaf = new WorkspacePane(Guid.NewGuid(), created.Id);
            if (current() && source.TrySplit(source.ActivePaneId, leaf, Guid.NewGuid(), axis, 50, out var next))
            {
                staged = createView(leaf);
                await staged.ConnectAsync();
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

    internal WorkspacePaneView? Install(WindowPaneState state, WorkspaceLayout next,
        Action<WorkspacePane, WorkspacePaneView> configure)
    {
        if (staged is not { } view || state.ActiveLayout != source || view.PaneId != next.ActivePaneId ||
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
