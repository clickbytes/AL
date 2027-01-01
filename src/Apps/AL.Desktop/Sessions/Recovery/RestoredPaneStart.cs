using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Installs a newly created terminal only while the confirmed placeholder and its owner are still current.</summary>
internal sealed class RestoredPaneStart(IOpenWindow window, PaneIdentities identities, RecoveryPlacement placement,
    EndedPanes ended, IActivity activityBar, INotices notices, ILayoutSaver saver)
{
    /// <summary>Starts a terminal and shows it in the empty saved pane. The start returns null when it started nothing.</summary>
    internal async Task<WorkspaceLayout?> StartInRestoredPaneAsync(Guid tabId, Guid paneId,
        Func<WorkspacePaneSnapshot, Guid, Func<bool>, Task<WorkspaceSessionLink?>> start)
    {
        if (window.Phases.IsClosing || window.Phases.IsChangingLayout || !identities.Saved.TryGetValue(paneId, out var saved) ||
            !window.Panes.Layouts.TryGetValue(tabId, out var layout) || !layout.Panes.Any(leaf => leaf.PaneId == paneId && leaf.SessionId is null))
            return null;
        var generation = window.Host.Generation;
        bool IsCurrent() => !window.Phases.IsClosing && window.Host.Generation == generation && window.Host.Connected &&
            window.Panes.Layouts.GetValueOrDefault(tabId) == layout && identities.Saved.GetValueOrDefault(paneId) == saved;
        using var phase = window.Phases.Enter(WindowPhase.Splitting, notices.Refuse);
        if (phase is null) return null;
        using var activity = activityBar.Begin("Starting terminal…");
        using var local = window.Panes.Views.GetValueOrDefault(paneId)?.Header.Activity.Begin("Starting…");
        Pane? pending = null;
        try
        {
            var created = await start(saved, generation, IsCurrent);
            if (created is null) return null;
            if (!IsCurrent())
            {
                if (!window.Phases.IsClosing) notices.Post("The saved pane changed. The new terminal remains available in Explorer.", NoticeSeverity.Warning);
                return null;
            }
            var leaf = new WorkspacePane(paneId, created.SessionId);
            pending = placement.Prepare(leaf, created.OwnerGeneration);
            await pending.ConnectAsync();
            // A program can end at any moment of its start. The pane then says how.
            async Task<bool> EndedAlreadyAsync() => pending!.Controller.Current is not { Exited: false } && IsCurrent() &&
                await ended.ShowEarlyEndAsync(tabId, paneId, created.SessionId, generation);
            if (await EndedAlreadyAsync()) return window.Panes.Layouts.GetValueOrDefault(tabId);
            if (!IsCurrent() || pending.Controller.Generation != generation ||
                pending.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != created.SessionId ||
                !layout.TryBind(paneId, created.SessionId, out var next))
            {
                var why = pending.Refusal ?? "The saved pane changed.";
                if (!window.Phases.IsClosing) notices.Post($"{why} The new terminal remains available in Explorer.", NoticeSeverity.Warning);
                return null;
            }
            if (!window.Panes.Views.TryGetValue(paneId, out var old)) return null;
            await pending.Controller.ClaimIfFreeAsync();
            if (window.Panes.Views.GetValueOrDefault(paneId) == old && await EndedAlreadyAsync()) return window.Panes.Layouts.GetValueOrDefault(tabId);
            if (!IsCurrent() || window.Panes.Views.GetValueOrDefault(paneId) != old ||
                pending.Controller.Generation != generation || pending.Controller.Current is not { Exited: false } live ||
                live.Id != created.SessionId) return null;
            pending.SetFontSize(old.Terminal.TerminalFontSize, old.FontSizeOverride.HasValue);
            placement.Configure(leaf, pending);
            identities.Saved.Remove(paneId);
            placement.Replace(tabId, paneId, next, old, pending);
            pending = null;
            await old.DisposeAsync();
            saver.Changed();
            return next;
        }
        finally
        {
            if (pending is not null) await pending.DisposeAsync();
        }
    }
}
