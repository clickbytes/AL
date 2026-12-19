namespace AL.Desktop;

// Keep the tentative observer private until its connection and the original
// layout have both been checked. An abandoned split leaves the shell in Overview.
internal sealed class PaneSplitOperation(WorkspaceLayout source, WorkspaceAxis axis, Guid generation,
    string shell, string? domain) : IAsyncDisposable
{
    private WorkspacePaneView? staged;

    internal async Task<WorkspaceLayout?> PrepareAsync(Func<bool> current,
        Func<WorkspacePane, WorkspacePaneView> createView, Action<string> report)
    {
        await using var creator = new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !current()) return null;
        if (domain is null) await creator.CreateAsync(shell, (80, 24));
        else await creator.CreateInDomainAsync(shell, (80, 24), domain);
        if (creator.Current is not { Exited: false } created)
        {
            report(creator.Message);
            return null;
        }
        await creator.DetachAsync();
        var leaf = new WorkspacePane(Guid.NewGuid(), created.Id);
        if (current() && source.TrySplit(source.ActivePaneId, leaf, Guid.NewGuid(), axis, 50, out var next))
        {
            staged = createView(leaf);
            await staged.ConnectAsync();
            if (current() && staged.Controller.Generation == generation &&
                staged.Controller.Current is { Exited: false } attached && attached.Id == created.Id)
                return next;
        }
        report("Could not split. The new session is available in Overview.");
        return null;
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

    public ValueTask DisposeAsync() => staged?.DisposeAsync() ?? ValueTask.CompletedTask;
}
