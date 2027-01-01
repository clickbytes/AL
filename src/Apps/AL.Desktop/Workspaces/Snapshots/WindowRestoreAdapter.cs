using AL.Workspaces;

namespace AL.Desktop;

internal sealed record PendingRestoredPane(WorkspacePaneView View, WorkspacePaneSnapshot Binding);
internal sealed record PendingRestoredScreen(Guid ViewId, Guid? SavedId, WorkspaceLayout Layout,
    IReadOnlyDictionary<Guid, PendingRestoredPane> Panes, string? DisplayName, string? MarkerId = null);

// Staged panes belong to the caller until installation. An unsuccessful build
// releases its own views, including partially configured ones.
internal static class WindowRestoreAdapter
{
    internal static async Task<PendingRestoredScreen> CreateAsync(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans,
        bool preserveIds, Func<WorkspacePane, Guid?, WorkspacePaneView> create,
        Action<Guid, WorkspacePane, PendingRestoredPane, WorkspaceRestoreStatus> configure)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(plans);
        if (tab.Id == Guid.Empty || tab.Root is null)
            throw new InvalidDataException("Invalid saved screen.");
        var layout = PaneWorkspaceSnapshotMapper.Restore(tab, plans);
        var metadata = tab.Root.EnumeratePanes().ToDictionary(pane => pane.Id);
        var states = plans.Where(plan => metadata.ContainsKey(plan.PaneId)).ToDictionary(plan => plan.PaneId);
        var tabId = Guid.NewGuid();
        var active = Guid.Empty;
        var pending = new Dictionary<Guid, PendingRestoredPane>();
        try
        {
            var root = RecreateRestoredNode(layout.Root);
            if (!WorkspaceLayout.TryRestore(root, active, out var restored)) throw new InvalidDataException("Invalid restored screen.");
            return new(tabId, preserveIds ? tab.Id : null, restored, pending, tab.DisplayName, tab.MarkerId);
        }
        catch
        {
            await DisposePanesAsync(pending.Values);
            throw;
        }

        WorkspaceNode RecreateRestoredNode(WorkspaceNode node)
        {
            Guid id = preserveIds ? node.Id : Guid.NewGuid();
            if (node is WorkspaceSplit branch)
                return new WorkspaceSplit(id, branch.Axis, branch.FirstPercent,
                    RecreateRestoredNode(branch.First), RecreateRestoredNode(branch.Second));
            var original = (WorkspacePane)node;
            var binding = metadata[original.PaneId];
            var state = states[original.PaneId].Status;
            var leaf = new WorkspacePane(id, original.SessionId);
            if (original.PaneId == layout.ActivePaneId) active = id;
            var view = create(leaf, binding.Session?.OwnerGeneration);
            var pane = new PendingRestoredPane(view, binding);
            pending.Add(id, pane);
            view.Terminal.TerminalFontSize = binding.FontSizeDip ?? view.Terminal.TerminalFontSize;
            if (state != WorkspaceRestoreStatus.AttachAvailable)
                view.SetPlaceholder(WorkspaceStyle.ProfileLabel(binding.ProfileId), state);
            configure(tabId, leaf, pane, state);
            return leaf;
        }
    }

    internal static void CheckObservers(PendingRestoredScreen pending)
    {
        foreach (var pane in pending.Panes.Values)
        {
            var observer = pane.View.Controller;
            if (pane.Binding.Session is not { } link || observer.Generation != link.OwnerGeneration ||
                observer.Current is not { CanWrite: false, Exited: false } live || live.Id != link.SessionId)
                throw new InvalidOperationException("A terminal changed while the screen was moving.");
        }
    }

    internal static async Task AttachAsync(PendingRestoredScreen screen, Func<bool> closing,
        Func<Guid, Guid, Guid, PendingRestoredPane, Task>? recover, Action? resolved = null)
    {
        foreach (var leaf in screen.Layout.Panes)
        {
            if (closing()) throw new InvalidOperationException("The destination window is closing.");
            if (leaf.SessionId is not Guid sessionId)
            {
                resolved?.Invoke();
                continue;
            }
            var pane = screen.Panes[leaf.PaneId];
            await pane.View.ConnectAsync();
            if (closing()) throw new InvalidOperationException("The destination window is closing.");
            if (pane.View.Controller.Current is not { Exited: false, CanWrite: false } current ||
                current.Id != sessionId || pane.View.Controller.Generation != pane.Binding.Session?.OwnerGeneration)
            {
                if (recover is null)
                    throw new InvalidOperationException($"Cannot attach to the saved terminal. {pane.View.Controller.Message}");
                await recover(screen.ViewId, leaf.PaneId, sessionId, pane);
            }
            resolved?.Invoke();
        }
    }

    internal static Task DisposeAsync(PendingRestoredScreen screen) => DisposePanesAsync(screen.Panes.Values);

    private static async Task DisposePanesAsync(IEnumerable<PendingRestoredPane> panes)
    {
        try { await Task.WhenAll(panes.Select(pane => pane.View.DisposeAsync().AsTask())); }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Tentative screen cleanup failed: {0}", failure.Message);
        }
    }
}
