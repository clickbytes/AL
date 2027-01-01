using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The destination installs an attached screen only after both windows pass their final checks.</summary>
internal sealed record ScreenReceiver(INewWindow Window, Func<bool> Visible, ScreenOrigins Origins,
    PaneIdentities Identities, IActivity Activity, INotices Notices, ILayoutSaver Layout, IRedraw Redraw,
    IActivePane Active, Action<TerminalTheme?> CommitTheme,
    Func<WorkspaceTabSnapshot, IReadOnlyList<WorkspacePaneRestore>, Task<PendingRestoredScreen>> Create,
    Func<PendingRestoredScreen, Task> Attach, Action<PendingRestoredScreen> Check,
    Action<PendingRestoredScreen> Install, Func<Guid?, bool> Select)
{
    internal bool Closing => Window.Phases.IsClosing;
}

/// <summary>Orchestrates a screen move between two windows. The source remains intact until commit.</summary>
internal sealed class ScreenTransfer(IOpenWindow owner, ScreenOrigins origins, PaneIdentities identities,
    ScreenLayoutState screens, WindowNavigationState navigation, PaneLifecycle lifecycle, IActivity activity,
    INotices notices, ILayoutSaver save, IRedraw redraw, Func<WorkspaceWindowSnapshot?> capture,
    Func<WorkspaceSnapshot, Task<WorkspaceAttachPlan>> plan, Func<Exception, bool> snapshotFailure,
    Func<TerminalTheme?> theme, Func<IEnumerable<ScreenReceiver>> available, Func<ScreenReceiver> createDestination)
{
    internal IEnumerable<WorkspaceCommand> ScreenMoveCommands(Guid active)
    {
        yield return new("Move screen to new window", "", () => MoveScreenAsync(active, null),
            UnavailableReason: owner.Screens.Views.Count > 1 ? null : CommandAvailability.OnlyOneScreen, Id: "screen.move",
            Variant: "window");
        var destinations = available().Where(other => other.Window != owner && !other.Closing &&
            other.Window.Workspace.Id == owner.Workspace.Id && other.Visible() && !other.Window.Phases.IsRestoringLayout).ToArray();
        for (int i = 0; i < destinations.Length; i++)
        {
            var target = destinations[i];
            var title = destinations.Length == 1 ? "Move screen to other window" : $"Move screen to window {i + 1}";
            yield return new(title, "", () => MoveScreenAsync(active, target), Id: "screen.move",
                TargetId: target.Origins.WindowId, PerObject: true);
        }
    }

    internal async Task MoveScreenAsync(Guid active, ScreenReceiver? destination)
    {
        if (owner.Phases.IsClosing || owner.Phases.IsChangingLayout || owner.Host.Busy || !owner.Host.Connected ||
            owner.Panes.DisplayedScreen != active || owner.Screens.FindView(active) is not { } source ||
            !owner.Panes.Layouts.TryGetValue(active, out var original) || destination?.Window == owner ||
            destination is null && owner.Screens.Views.Count < 2 ||
            destination is not null && (destination.Window.Workspace.Id != owner.Workspace.Id || destination.Closing ||
                !destination.Visible() || destination.Window.Phases.IsChangingLayout || destination.Window.Host.Busy))
        {
            if (!owner.Phases.IsClosing) notices.Post("The screen was not moved: a window was busy or changed. Try again.", NoticeSeverity.Warning);
            return;
        }
        if (destination is null && WorkspaceWindowLimit.Refusal(owner.Workspace) is { } refusal)
        {
            notices.Post(refusal, NoticeSeverity.Warning);
            return;
        }
        var saved = capture();
        if (saved is null || origins.SavedId(active) is not Guid screenId) return;
        var move = new ScreenMoveCoordinator(owner.Workspace.Id, saved, screenId);
        var target = destination ?? createDestination();
        using var moving = activity.Begin("Moving screen…");
        using var receiving = target.Activity.Begin("Receiving screen…");
        var origin = origins.Find(active);
        var generation = owner.Host.Generation;
        var originalTree = screens.Root;
        var revision = navigation.Revision;
        var maximized = screens.IsMaximized;
        PendingRestoredScreen? staged = null;
        WorkspaceTab? next = null;
        using var leaving = owner.Phases.Enter(WindowPhase.Moving, notices.Refuse);
        using var arriving = target.Window.Phases.Enter(WindowPhase.ImportingScreen, notices.Refuse);
        if (leaving is null || arriving is null)
        {
            if (destination is null) await target.Window.DiscardAsync();
            return;
        }
        try
        {
            await move.TransferAsync(plan, StageAsync, ReleaseAsync, Commit, RollbackAsync);
            var disposal = lifecycle.DisposeTabPanesAsync(active);
            try
            {
                var imported = staged!.ViewId;
                target.Origins.Received(imported, origin, origins.WindowId, saved);
                target.Window.Navigator.LeavePage();
                target.Select(imported);
                target.Window.Navigator.BringForward();
                target.Active.Terminal.Focus();
                target.Notices.Post("Screen moved. Take control to write to a terminal.", NoticeSeverity.Information);
                redraw.Window();
                if (next is { } adjacent)
                {
                    var nextId = screens.SelectAfterRemoval(originalTree, adjacent.ViewId, owner.Screens.Views.Select(tab => tab.ViewId));
                    await owner.Navigator.ShowScreenAsync(nextId);
                }
            }
            finally { await disposal; }
            if (!owner.Phases.IsClosing && owner.Screens.Views.Count == 0) owner.Close();
        }
        catch (Exception failure) when (snapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            if (move.Committed)
            {
                if (!target.Closing) target.Notices.Post($"Screen moved, but cleanup failed. {failure.Message}", NoticeSeverity.Failure);
            }
            else if (!owner.Phases.IsClosing) notices.Post($"Could not move the screen. {failure.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            arriving.Dispose();
            leaving.Dispose();
            if (!target.Closing) target.Redraw.Window();
            if (move.Committed && !target.Closing) target.Layout.Changed();
            if (!owner.Phases.IsClosing) save.Changed();
        }

        void RequireCurrent()
        {
            if (owner.Phases.IsClosing || target.Closing || target.Window.Phases.IsRearranging || target.Window.Phases.IsRestoringLayout ||
                target.Window.Host.Busy || navigation.Revision != revision || screens.Root != originalTree ||
                screens.IsMaximized != maximized || owner.Host.Generation != generation ||
                owner.Screens.FindView(active) != source || owner.Panes.Layouts.GetValueOrDefault(active) != original ||
                origins.SavedId(active) != screenId || owner.Panes.DisplayedScreen != active)
                throw new InvalidOperationException("The screen changed during the move.");
        }

        async Task StageAsync(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans)
        {
            RequireCurrent();
            if (destination is null)
            {
                target.CommitTheme(theme());
                await target.Window.Host.StartAsync();
            }
            RequireCurrent();
            if (destination is not null && !target.Visible() || !target.Window.Host.Connected || target.Window.Host.Generation != generation)
                throw new InvalidOperationException("The destination window is unavailable.");
            staged = await target.Create(tab, plans);
            await target.Attach(staged);
            WindowRestoreAdapter.CheckObservers(staged);
            target.Check(staged);
        }

        Task ReleaseAsync()
        {
            RequireCurrent();
            if (!target.Window.Host.Connected || target.Window.Host.Generation != generation ||
                destination is not null && !target.Visible())
                throw new InvalidOperationException("The destination window changed.");
            return Task.CompletedTask;
        }

        void Commit()
        {
            RequireCurrent();
            if (destination is null)
            {
                if (WorkspaceWindowLimit.Refusal(owner.Workspace) is { } full) throw new InvalidOperationException(full);
                target.Window.Show();
            }
            RequireCurrent();
            if (!target.Visible() || target.Closing || !target.Window.Host.Connected || target.Window.Host.Generation != generation)
                throw new InvalidOperationException("The destination window changed.");
            WindowRestoreAdapter.CheckObservers(staged!);
            target.Install(staged!);
            next = owner.Screens.RemoveView(active);
            if (navigation.SelectedScreen == active) navigation.SelectedScreen = null;
            origins.Remove(active);
            foreach (var pane in original.Panes)
            {
                // The destination may not know a connection that this window holds in memory.
                if (pane.SessionId is Guid session) identities.ShareConnection(session, target.Identities);
                identities.Forget(pane.PaneId);
            }
            navigation.ViewChanged();
            navigation.Invalidate();
        }

        async Task RollbackAsync()
        {
            if (staged is not null) await WindowRestoreAdapter.DisposeAsync(staged);
            if (destination is null) await target.Window.DiscardAsync();
        }
    }
}
