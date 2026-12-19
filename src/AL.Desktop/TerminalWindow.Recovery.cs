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
