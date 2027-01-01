using AL.Workspaces;

namespace AL.Desktop;

internal sealed class UnavailablePane(IOpenWindow window, RecoveryPlacement placement, RecoveryMenu menu, EndedPanes endings)
{
    internal async Task RecoverUnavailablePaneAsync(Guid tab, Guid id, Guid session, PendingRestoredPane pending)
    {
        if (window.Phases.IsClosing || window.Panes.Views.GetValueOrDefault(id) != pending.View || !window.Panes.Layouts.TryGetValue(tab, out var layout) ||
            !layout.TryUnbind(id, session, out var next))
            throw new InvalidOperationException("The saved pane changed during restore.");
        var binding = pending.Binding;
        var leaf = new WorkspacePane(id, null);
        var placeholder = placement.Create(leaf, null);
        placeholder.SetFontSize(pending.View.Terminal.TerminalFontSize, pending.View.FontSizeOverride.HasValue);
        var owner = pending.View.Controller.Generation;
        if (owner == Guid.Empty) owner = window.Host.Generation;
        var state = owner != Guid.Empty && binding.Session is { } link && owner != link.OwnerGeneration
            ? WorkspaceRestoreStatus.OwnerChanged : WorkspaceRestoreStatus.Unknown;
        placeholder.SetPlaceholder(WorkspaceStyle.ProfileLabel(binding.ProfileId), state);
        placement.Configure(leaf, placeholder);
        menu.AddRecoveryActions(tab, id, placeholder, binding);
        placement.Replace(tab, id, next, pending.View, placeholder);
        await pending.View.DisposeAsync();
        // A terminal that ended while no window showed it says how.
        if (binding.Session is { } ended && owner == ended.OwnerGeneration)
            await endings.ShowEarlyEndAsync(tab, id, ended.SessionId, owner, closesByRule: false);
    }
}
