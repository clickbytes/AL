using AL.Session.Contracts;

namespace AL.Desktop;

// Keep the tentative observer private until its connection and the original
// layout have both been checked. An abandoned split leaves the shell in Overview.
internal sealed class PaneSplitOperation(WorkspaceLayout source, WorkspaceAxis axis, Guid generation,
    string shell, string? domain, SshDestination? sshDestination = null, ShellStarter? starter = null) : IAsyncDisposable
{
    private WorkspacePaneView? staged;

    internal async Task<WorkspaceLayout?> PrepareAsync(Func<bool> current,
        Func<WorkspacePane, WorkspacePaneView> createView, Action<string> report)
    {
        await using var creator = new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !current()) return null;
        if (sshDestination is not null)
            await creator.CreateSshAsync(sshDestination, (80, 24), domain);
        else await (starter ?? ShellStarter.BuiltInOnly).StartAsync(creator, new(shell, Domain: domain), (80, 24),
            stillWanted: current);
        if (creator.Current is not { Exited: false } created)
        {
            report(creator.Message);
            return null;
        }
        if (sshDestination is null) await creator.DetachAsync();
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
                    if (sshDestination is not null) await creator.DetachAsync();
                    prepared = true;
                    return next;
                }
            }
            report(sshDestination is null ? "Could not split. The new session is available in Overview."
                : "Could not install the new SSH pane.");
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
                if (sshDestination is not null && creator.Current is { CanWrite: true, Exited: false } active && active.Id == created.Id)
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
            if (sshDestination is not null)
            {
                await view.Controller.ClaimIfFreeAsync();
                if (view.Controller.Current is { CanWrite: true, Exited: false } active)
                    await view.Controller.CloseAsync(active.Id, active.Epoch);
            }
        }
        finally { await view.DisposeAsync(); }
    }
}
