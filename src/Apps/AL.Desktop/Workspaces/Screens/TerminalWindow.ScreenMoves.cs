using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private sealed record ScreenOrigin(Guid Window, WorkspaceScreenLayout Tree);
    private readonly Dictionary<Guid, ScreenOrigin> screenOrigins = [];

    private IEnumerable<WorkspaceCommand> ScreenMoveCommands(Guid active)
    {
        yield return new("Move screen to new window", "", () => MoveScreenAsync(active, null),
            UnavailableReason: tabs.Views.Count > 1 ? null : CommandAvailability.OnlyOneScreen, Id: "screen.move",
            Variant: "window");
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime) yield break;
        var destinations = lifetime.Windows.OfType<TerminalWindow>().Where(window => window != this && !window.closing &&
            window.Workspace.Id == Workspace.Id && window.IsVisible && !window.Phases.IsRestoringLayout).ToArray();
        for (int i = 0; i < destinations.Length; i++)
        {
            var target = destinations[i];
            var title = destinations.Length == 1 ? "Move screen to other window" : $"Move screen to window {i + 1}";
            yield return new(title, "", () => MoveScreenAsync(active, target), Id: "screen.move",
                TargetId: target.snapshotMap.WindowId, PerObject: true);
        }
    }

    private async Task MoveScreenAsync(Guid active, TerminalWindow? destination)
    {
        if (closing || Phases.IsChangingLayout || controller.Busy || !controller.Connected ||
            displayedTab != active || tabs.FindView(active) is not { } source ||
            !layouts.TryGetValue(active, out var original) || destination == this ||
            destination is null && tabs.Views.Count < 2 ||
            destination is not null && (destination.Workspace.Id != Workspace.Id || destination.closing ||
                !destination.IsVisible || destination.Phases.IsChangingLayout || destination.controller.Busy))
        {
            if (!closing) Notify("The screen was not moved: a window was busy or changed. Try again.", NoticeSeverity.Warning);
            return;
        }
        if (destination is null && WorkspaceWindowLimit.Refusal(Workspace) is { } refusal)
        {
            Notify(refusal, NoticeSeverity.Warning);
            return;
        }
        var saved = CaptureMainWindow();
        if (saved is null || snapshotMap.SavedId(active) is not Guid screenId) return;
        var move = new ScreenMoveCoordinator(Workspace.Id, saved, screenId);
        var target = destination ?? new TerminalWindow(true, Workspace, services: Services);
        using var moving = statusBar.Activity.Begin("Moving screen…");
        using var receiving = target.statusBar.Activity.Begin("Receiving screen…");
        var origin = screenOrigins.GetValueOrDefault(active);
        var lease = new ScreenMoveSource(controller, source);
        var generation = lease.Generation;
        var originalTree = screens.Root;
        var revision = navigation.Revision;
        var maximized = screens.IsMaximized;
        PendingRestoredScreen? staged = null;
        WorkspaceTab? next = null;
        using var leaving = Phases.Enter(WindowPhase.Moving, Refuse);
        using var arriving = target.Phases.Enter(WindowPhase.ImportingScreen, Refuse);
        if (leaving is null || arriving is null) return;
        try
        {
            await move.TransferAsync(snapshot => GetResumePlansAsync(snapshot), StageAsync, ReleaseAsync, Commit, RollbackAsync);
            var disposal = DisposeTabPanesAsync(active);
            try
            {
                var imported = staged!.ViewId;
                if (origin?.Window == target.snapshotMap.WindowId)
                    target.RestoreScreenPosition(origin);
                else
                    target.screenOrigins[imported] = new(snapshotMap.WindowId, saved.VisibleScreens());
                target.tools.ReturnToTerminal();
                target.TrySelectRestoredTab(imported);
                target.BringForward();
                target.ActiveTerminal.Focus();
                target.Notify("Screen moved. Take control to write to a terminal.", NoticeSeverity.Information);
                Refresh();
                if (next is { } adjacent)
                {
                    var nextId = screens.SelectAfterRemoval(originalTree, adjacent.ViewId, tabs.Views.Select(tab => tab.ViewId));
                    await SelectViewAsync(nextId);
                }
            }
            finally { await disposal; }
            if (!closing && tabs.Views.Count == 0) Close();
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            if (move.Committed)
            {
                if (!target.closing) target.Notify($"Screen moved, but cleanup failed. {failure.Message}", NoticeSeverity.Failure);
            }
            else if (!closing) Notify($"Could not move the screen. {failure.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            arriving.Dispose();
            leaving.Dispose();
            if (!target.closing) target.Refresh();
            if (move.Committed && !target.closing) target.MarkMainSnapshotDirty();
            if (!closing) MarkMainSnapshotDirty();
        }

        void RequireCurrent()
        {
            // Detaching the primary clears displayedTab during RefreshWorkspace.
            if (closing || target.closing || target.Phases.IsRearranging || target.Phases.IsRestoringLayout ||
                target.controller.Busy ||
                !lease.Detached && (navigation.Revision != revision || screens.Root != originalTree || screens.IsMaximized != maximized) ||
                controller.Generation != generation || tabs.FindView(active) != source ||
                layouts.GetValueOrDefault(active) != original || snapshotMap.SavedId(active) != screenId ||
                displayedTab != active && !(lease.Detached && displayedTab is null))
                throw new InvalidOperationException("The screen changed during the move.");
        }

        async Task StageAsync(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans)
        {
            RequireCurrent();
            if (destination is null)
            {
                target.CommitTheme(themeSelection.Own);
                await target.controller.StartAsync();
            }
            RequireCurrent();
            if (destination is not null && !target.IsVisible || !target.controller.Connected || target.controller.Generation != generation)
                throw new InvalidOperationException("The destination window is unavailable.");
            staged = await target.CreateRestoredScreenAsync(tab, plans, preserveIds: true);
            await target.AttachRestoredScreenAsync(staged);
            WindowRestoreAdapter.CheckObservers(staged);
            target.CheckScreenInstallation(staged);
        }

        Task ReleaseAsync()
        {
            RequireCurrent();
            if (!target.controller.Connected || target.controller.Generation != generation ||
                destination is not null && !target.IsVisible)
                throw new InvalidOperationException("The destination window changed.");
            return lease.ReleaseAsync();
        }

        void Commit()
        {
            RequireCurrent();
            if (destination is null)
            {
                if (WorkspaceWindowLimit.Refusal(Workspace) is { } full) throw new InvalidOperationException(full);
                target.Show();
            }
            RequireCurrent();
            if (!target.IsVisible || target.closing || !target.controller.Connected || target.controller.Generation != generation)
                throw new InvalidOperationException("The destination window changed.");
            WindowRestoreAdapter.CheckObservers(staged!);
            target.InstallRestoredScreen(staged!);
            next = tabs.RemoveView(active);
            if (navigation.RestoredScreen == active) navigation.RestoredScreen = null;
            snapshotMap.Remove(active);
            screenOrigins.Remove(active);
            screenNames.Remove(active);
            foreach (var pane in original.Panes)
            {
                // The destination may not know a connection that this window holds in memory.
                if (pane.SessionId is Guid session) identities.ShareConnection(session, target.identities);
                identities.Forget(pane.PaneId);
            }
            navigation.ViewChanged();
            navigation.Invalidate();
        }

        async Task RollbackAsync()
        {
            try
            {
                if (staged is not null) await WindowRestoreAdapter.DisposeAsync(staged);
                if (destination is null) await target.CloseForRestoreRollbackAsync();
            }
            finally
            {
                await lease.RollbackAsync(
                    () => !closing && displayedTab is null && tabs.FindView(active) == source,
                    RestoreSourceLayout);
            }
        }

        bool RestoreSourceLayout()
        {
            if (closing || displayedTab != active || tabs.FindView(active) != source) return false;
            if (originalTree is not null && WorkspaceScreenLayoutOperations.Leaves(originalTree)
                .All(id => tabs.FindView(id) is not null && layouts.ContainsKey(id)))
            {
                screens.SetLayout(originalTree);
                if (screens.IsMaximized != maximized) screens.ToggleMaximize(active);
                RenderScreens();
            }
            return true;
        }
    }

    private void RestoreScreenPosition(ScreenOrigin origin)
    {
        if (snapshotMap.MapVisible(tabs, origin.Tree) is { } tree) screens.SetLayout(tree);
    }
}
