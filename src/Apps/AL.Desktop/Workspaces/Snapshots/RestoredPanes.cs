using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Build the pane views before installation. Attach their sessions only once all windows are ready.</summary>
internal sealed class RestoredPanes(Func<WorkspacePane, Guid?, Pane> create, Action<WorkspacePane, Pane> configure,
    Action<Guid, Guid, Pane, WorkspacePaneSnapshot> addRecovery,
    Func<Guid, Guid, Guid, PendingRestoredPane, Task> recover,
    ConnectionCatalog connections, PaneIdentities identities, IWindowLife life)
{
    internal Task<PendingRestoredScreen> CreateAsync(WorkspaceTabSnapshot tab,
        IReadOnlyList<WorkspacePaneRestore> plans, bool preserveIds) =>
        WindowRestoreAdapter.CreateAsync(tab, plans, preserveIds,
            create,
            (tabId, leaf, pane, state) =>
            {
                if (pane.Binding.FontSizeDip is int savedSize)
                    pane.View.SetFontSize(savedSize, isOverride: true);
                configure(leaf, pane.View);
                if (state != WorkspaceRestoreStatus.AttachAvailable)
                    addRecovery(tabId, leaf.PaneId, pane.View, pane.Binding);
            });

    internal async Task AttachAsync(PendingRestoredScreen screen, bool allowPlaceholder = false,
        Action? resolved = null)
    {
        await WindowRestoreAdapter.AttachAsync(screen, () => life.Ending, allowPlaceholder ? recover : null,
            resolved);
        var catalog = connections.Profiles;
        if (screen.Panes.Values.Any(pending => pending.Binding.ConnectionProfileId is not null) && catalog.Length == 0)
        {
            try { catalog = await Task.Run(() => ConnectionProfileStore.Open().List().ToArray()); }
            catch (Exception failure) when (ConnectionCatalog.IsReadFailure(failure))
            { System.Diagnostics.Trace.TraceWarning("Could not load SSH profile mappings during restore: {0}", failure.Message); }
        }
        foreach (var (paneId, pending) in screen.Panes)
        {
            if (pending.Binding.ConnectionProfileId is not Guid profileId || pending.Binding.Session is not { } link ||
                pending.View.Controller.Current is not { Exited: false } live || live.Id != link.SessionId ||
                pending.View.Controller.Generation != link.OwnerGeneration) continue;
            var profile = catalog.FirstOrDefault(item => item.Id == profileId);
            if (profile is { Protocol: ConnectionProtocol.Ssh }) identities.Connections[live.Id] = profile;
        }
    }
}
