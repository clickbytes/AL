using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void AddRecoveryActions(Guid tab, Guid id, WorkspacePaneView view, WorkspaceSessionLink? link)
    {
        if (view.ContextMenu is not { } menu) return;
        menu.Items.Add(RecoveryMenuItem());
        if (link is not null)
        {
            var retry = new MenuItem { Header = "Retry connection" };
            retry.Click += async (_, _) => await RetryObserverAsync(tab, id, view, link);
            menu.Items.Add(retry);
        }
        var start = new MenuItem { Header = "Start saved profile" };
        start.Click += async (_, _) => await StartSingleSavedProfileAsync(tab, id);
        menu.Items.Add(start);
        var recoverScreen = new MenuItem { Header = RecoverScreenCommand };
        recoverScreen.Click += async (_, _) => await RecoverScreenAsync(tab);
        menu.Opened += (_, _) => recoverScreen.IsVisible = CanRecoverScreen(tab);
        menu.Items.Add(recoverScreen);
    }

    private async Task RecoverUnavailablePaneAsync(Guid tab, Guid id, Guid session, PendingRestoredPane pending)
    {
        if (closing || panes.GetValueOrDefault(id) != pending.View || !layouts.TryGetValue(tab, out var layout) ||
            !layout.TryUnbind(id, session, out var next))
            throw new InvalidOperationException("The saved pane changed during restore.");
        var binding = pending.Binding;
        var leaf = new WorkspacePane(id, null);
        var placeholder = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme);
        placeholder.Terminal.TerminalFontSize = pending.View.Terminal.TerminalFontSize;
        var owner = pending.View.Controller.Generation;
        if (owner == Guid.Empty) owner = controller.Generation;
        var state = owner != Guid.Empty && binding.Session is { } link && owner != link.OwnerGeneration
            ? WorkspaceRestoreStatus.OwnerChanged : WorkspaceRestoreStatus.Unknown;
        placeholder.SetPlaceholder(ShellName(binding.ProfileId), state);
        ConfigurePaneMenu(leaf, placeholder);
        AddRecoveryActions(tab, id, placeholder, binding.Session);
        ReplaceRecoveredPane(tab, id, next, pending.View, placeholder);
        await pending.View.DisposeAsync();
    }

    private async Task RetryObserverAsync(Guid tab, Guid id, WorkspacePaneView placeholder, WorkspaceSessionLink link)
    {
        if (splitting || importingScreen || restoringMainSnapshot || closing ||
            panes.GetValueOrDefault(id) != placeholder || restoredPaneBindings.GetValueOrDefault(id)?.Session != link) return;
        splitting = true;
        var leaf = new WorkspacePane(id, link.SessionId);
        WorkspacePaneView? attempt = new(leaf, ActivateWorkspacePane, committedTheme)
            { ExpectedGeneration = link.OwnerGeneration };
        try
        {
            await attempt.ConnectAsync();
            if (closing || panes.GetValueOrDefault(id) != placeholder ||
                restoredPaneBindings.GetValueOrDefault(id) is not { } binding || binding.Session != link) return;
            var owner = attempt.Controller.Generation;
            if (owner != Guid.Empty && owner != link.OwnerGeneration)
            {
                placeholder.SetPlaceholder(ShellName(binding.ProfileId), WorkspaceRestoreStatus.OwnerChanged);
                controller.SetMessage(WorkspaceStyle.RestoreOwnerChangedDetail);
                return;
            }
            if (attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false, CanWrite: false } current || current.Id != link.SessionId ||
                !layouts.TryGetValue(tab, out var layout) || !layout.TryBind(id, link.SessionId, out var next))
            {
                controller.SetMessage("The saved terminal is unavailable. No new shell was started.");
                return;
            }
            await attempt.Controller.ClaimIfFreeAsync();
            if (closing || panes.GetValueOrDefault(id) != placeholder || layouts.GetValueOrDefault(tab) != layout ||
                restoredPaneBindings.GetValueOrDefault(id) != binding || attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false } live || live.Id != link.SessionId) return;
            attempt.Terminal.TerminalFontSize = placeholder.Terminal.TerminalFontSize;
            ConfigurePaneMenu(leaf, attempt);
            ReplaceRecoveredPane(tab, id, next, placeholder, attempt);
            attempt = null;
            await placeholder.DisposeAsync();
            MarkMainSnapshotDirty();
        }
        finally
        {
            splitting = false;
            if (attempt is not null) await attempt.DisposeAsync();
        }
    }

    private async Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, Func<bool>? stillConfirmed = null, string folder = "")
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen || !restoredPaneBindings.TryGetValue(paneId, out var saved) ||
            !layouts.TryGetValue(tabId, out var layout) || !layout.Panes.Any(leaf => leaf.PaneId == paneId && leaf.SessionId is null))
            return null;
        var generation = controller.Generation;
        bool IsCurrent() => !closing && controller.Generation == generation && controller.Connected &&
            layouts.GetValueOrDefault(tabId) == layout && restoredPaneBindings.GetValueOrDefault(paneId) == saved;
        splitting = true;
        WorkspacePaneView? pending = null;
        try
        {
            var created = await SavedProfileLauncher.StartAsync(saved, folder, preferredDomain, generation,
                () => IsCurrent() && stillConfirmed?.Invoke() != false, profileRecovery, controller.SetMessage);
            if (created is null) return null;
            if (!IsCurrent())
            {
                if (!closing) controller.SetMessage("The saved pane changed. The new session remains available in Overview.");
                return null;
            }
            var leaf = new WorkspacePane(paneId, created.SessionId);
            pending = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme)
            {
                ExpectedGeneration = created.OwnerGeneration
            };
            pending.Terminal.TerminalFontSize = saved.FontSizeDip ?? pending.Terminal.TerminalFontSize;
            await pending.ConnectAsync();
            if (!IsCurrent() || pending.Controller.Generation != generation ||
                pending.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != created.SessionId ||
                !layout.TryBind(paneId, created.SessionId, out var next))
            {
                if (!closing) controller.SetMessage("The saved pane changed. The new session remains available in Overview.");
                return null;
            }
            if (!panes.TryGetValue(paneId, out var old)) return null;
            await pending.Controller.ClaimIfFreeAsync();
            if (!IsCurrent() || panes.GetValueOrDefault(paneId) != old ||
                pending.Controller.Generation != generation || pending.Controller.Current is not { Exited: false } live ||
                live.Id != created.SessionId) return null;
            ConfigurePaneMenu(leaf, pending);
            restoredPaneBindings.Remove(paneId);
            ReplaceRecoveredPane(tabId, paneId, next, old, pending);
            pending = null;
            await old.DisposeAsync();
            MarkMainSnapshotDirty();
            return next;
        }
        finally
        {
            splitting = false;
            if (pending is not null) await pending.DisposeAsync();
        }
    }

    private void ReplaceRecoveredPane(Guid tab, Guid id, WorkspaceLayout next, WorkspacePaneView old, WorkspacePaneView view)
    {
        var hadFocus = old.Terminal.IsFocused;
        old.Controller.Changed -= RefreshActivePane;
        panes[id] = view;
        view.Controller.Changed += RefreshActivePane;
        layouts[tab] = next;
        if (displayedTab == tab) ShowPaneLayout(next);
        else screenViews.GetValueOrDefault(tab)?.ShowLayout(next);
        if (hadFocus && displayedTab == tab && next.ActivePaneId == id) view.FocusTerminal();
    }
}
