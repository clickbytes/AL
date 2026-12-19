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
        if (tabs.Views.Count > 1)
            yield return new("Move screen to new window", "", () => MoveScreenAsync(active, null));
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime) yield break;
        var destinations = lifetime.Windows.OfType<TerminalWindow>().Where(window => window != this &&
            window.Workspace.Id == Workspace.Id && window.IsVisible && !window.closing && !window.restoringMainSnapshot)
            .ToArray();
        for (int i = 0; i < destinations.Length; i++)
        {
            var target = destinations[i];
            var title = destinations.Length == 1 ? "Move screen to other window" : $"Move screen to window {i + 1}";
            yield return new(title, "", () => MoveScreenAsync(active, target));
        }
    }

    private async Task MoveScreenAsync(Guid active, TerminalWindow? destination)
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen || controller.Busy ||
            displayedTab != active || tabs.FindView(active) is not { } source ||
            !layouts.TryGetValue(active, out var original) || destination == this ||
            destination is not null && (destination.Workspace.Id != Workspace.Id || destination.closing ||
                destination.splitting || destination.controller.Busy)) return;
        var saved = CaptureMainWindow();
        if (saved is null || !snapshotTabIds.TryGetValue(active, out var screenId)) return;
        var tab = saved.Tabs.Single(item => item.Id == screenId);
        var target = destination ?? new TerminalWindow(true, Workspace);
        var committed = false;
        Guid? imported = null;
        splitting = true;
        try
        {
            var info = new WorkspaceSnapshotInfo(Guid.NewGuid(), Workspace.Id, DateTimeOffset.UtcNow, null,
                WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion);
            var snapshot = new WorkspaceSnapshot(info, [saved with { Tabs = [tab], ActiveTabId = tab.Id, ScreenLayout = null }]);
            var plan = await GetResumePlansAsync(snapshot);
            if (plan.Panes.Any(pane => pane.Status != WorkspaceRestoreStatus.AttachAvailable))
                throw new InvalidOperationException("The selected screen contains an unavailable terminal.");
            if (destination is null)
            {
                target.CommitTheme(committedTheme);
                target.Show();
                await target.controller.StartAsync();
            }
            if (closing || displayedTab != active || target.closing || target.splitting)
                throw new InvalidOperationException("The source or destination window changed.");
            imported = await target.ImportScreenAsync(tab, plan.Panes);
            if (closing || target.closing || tabs.FindView(active) != source || displayedTab != active ||
                layouts.GetValueOrDefault(active) != original)
                throw new InvalidOperationException("The screen changed during the move.");
            var origin = screenOrigins.GetValueOrDefault(active);
            if (!source.IsRestored)
            {
                await controller.DetachAsync(source.SessionId);
                if (controller.Current?.Id == source.SessionId)
                    throw new InvalidOperationException("Could not release the original terminal.");
            }
            var next = tabs.RemoveView(active);
            if (restoredTabSelection == active) restoredTabSelection = null;
            snapshotTabIds.Remove(active);
            screenOrigins.Remove(active);
            foreach (var pane in original.Panes) restoredPaneBindings.Remove(pane.PaneId);
            committed = true;
            await DisposeTabPanesAsync(active);
            activeViewRevision++;
            entries = null;
            Refresh();
            if (next is not null) await SelectViewAsync(next.ViewId);
            if (origin?.Window == target.mainSnapshotWindow)
                target.RestoreScreenPosition(origin);
            else
                target.screenOrigins[imported.Value] = new(mainSnapshotWindow, saved.VisibleScreens());
            target.tools.ReturnToTerminal();
            target.TrySelectRestoredTab(imported.Value);
            target.Activate();
            target.ActiveTerminal.Focus();
            target.controller.SetMessage("Screen moved. Take control to write to a terminal.");
            target.MarkMainSnapshotDirty();
            if (tabs.Views.Count == 0) Close();
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            if (!closing) controller.SetMessage($"Could not move the screen. {failure.Message}");
        }
        finally
        {
            splitting = false;
            if (!committed)
            {
                if (destination is null) await target.CloseForRestoreRollbackAsync();
                else if (imported is Guid id && !target.closing) await target.TryCloseRestoredTabAsync(id, false);
            }
            MarkMainSnapshotDirty();
        }
    }

    private void RestoreScreenPosition(ScreenOrigin origin)
    {
        var ids = snapshotTabIds.Where(item => tabs.FindView(item.Key) is not null)
            .ToDictionary(item => item.Value, item => item.Key);
        if (WorkspaceScreenLayoutOperations.Leaves(origin.Tree).All(ids.ContainsKey))
            screens.SetLayout(ScreenLayoutState.Map(origin.Tree, id => ids[id]));
    }
}
