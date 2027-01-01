using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Retries only the saved owner and session. A connected client claims the writer only when free.</summary>
internal sealed class RecoveredObserver(IOpenWindow window, PaneIdentities identities, RecoveryPlacement placement,
    INotices notices, IActivity activityBar, ILayoutSaver saver)
{
    internal async Task RetryObserverAsync(Guid tab, Guid id, Pane placeholder, WorkspaceSessionLink link)
    {
        if (window.Phases.IsChangingLayout || window.Phases.IsClosing ||
            window.Panes.Views.GetValueOrDefault(id) != placeholder || identities.Saved.GetValueOrDefault(id)?.Session != link) return;
        using var phase = window.Phases.Enter(WindowPhase.Splitting, notices.Refuse);
        if (phase is null) return;
        using var activity = activityBar.Begin("Reconnecting pane…");
        using var local = placeholder.Header.Activity.Begin("Reconnecting…");
        var leaf = new WorkspacePane(id, link.SessionId);
        Pane? attempt = placement.Create(leaf, link.OwnerGeneration);
        try
        {
            await attempt.ConnectAsync();
            if (window.Phases.IsClosing || window.Panes.Views.GetValueOrDefault(id) != placeholder ||
                identities.Saved.GetValueOrDefault(id) is not { } binding || binding.Session != link) return;
            var owner = attempt.Controller.Generation;
            if (owner != Guid.Empty && owner != link.OwnerGeneration)
            {
                placeholder.SetPlaceholder(WorkspaceStyle.ProfileLabel(binding.ProfileId), WorkspaceRestoreStatus.OwnerChanged);
                notices.Post(WorkspaceStyle.RestoreOwnerChangedDetail, NoticeSeverity.Warning);
                return;
            }
            if (attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false, CanWrite: false } current || current.Id != link.SessionId ||
                !window.Panes.Layouts.TryGetValue(tab, out var layout) || !layout.TryBind(id, link.SessionId, out var next))
            {
                notices.Post(attempt.Refusal ?? "The saved terminal is unavailable. No new shell was started.", NoticeSeverity.Warning);
                return;
            }
            await attempt.Controller.ClaimIfFreeAsync();
            if (window.Phases.IsClosing || window.Panes.Views.GetValueOrDefault(id) != placeholder || window.Panes.Layouts.GetValueOrDefault(tab) != layout ||
                identities.Saved.GetValueOrDefault(id) != binding || attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false } live || live.Id != link.SessionId) return;
            attempt.SetFontSize(placeholder.Terminal.TerminalFontSize, placeholder.FontSizeOverride.HasValue);
            placement.Configure(leaf, attempt);
            placement.Replace(tab, id, next, placeholder, attempt);
            attempt = null;
            await placeholder.DisposeAsync();
            saver.Changed();
        }
        finally
        {
            if (attempt is not null) await attempt.DisposeAsync();
        }
    }
}
