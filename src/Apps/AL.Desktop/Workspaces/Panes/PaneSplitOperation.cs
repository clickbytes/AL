namespace AL.Desktop;

// Keep the tentative observer private until its connection and the original
// layout have both been checked.
internal sealed class PaneSplitOperation(WorkspaceLayout source, WorkspaceAxis axis, Guid generation,
    PaneSplitStart start, Func<SessionController>? open = null) : IAsyncDisposable
{
    private WorkspacePaneView? staged;

    internal async Task<WorkspaceLayout?> PrepareAsync(Func<bool> current,
        Func<WorkspacePane, WorkspacePaneView> createView, Action<string> report, Action<string, NoticeSeverity> said)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        using var reports = new ForwardedReports(creator, said);
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !current())
        {
            report("The screen or its session host changed. Nothing was started.");
            return null;
        }
        await start.Create(creator, current);
        if (creator.Current is not { Exited: false } created)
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
            view.Controller.Generation != generation || view.Controller.Current is not { Exited: false } attached ||
            next.Panes.SingleOrDefault(pane => pane.PaneId == view.PaneId) is not { } leaf ||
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
            if (start.ClosesUnplaced)
            {
                await view.Controller.ClaimIfFreeAsync();
                if (view.Controller.Current is { CanWrite: true, Exited: false } active)
                    await view.Controller.CloseAsync(active.Id, active.Epoch);
            }
        }
        finally { await view.DisposeAsync(); }
    }
}
