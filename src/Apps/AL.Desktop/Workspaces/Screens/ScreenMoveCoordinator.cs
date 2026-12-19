using AL.Workspaces;

namespace AL.Desktop;

// A move stages observers, never new shells. The source and destination must both
// still be valid when the synchronous ownership change starts on the UI thread.
internal sealed class ScreenMoveCoordinator(Guid workspaceId, WorkspaceWindowSnapshot window, Guid screenId)
{
    internal WorkspaceTabSnapshot Screen { get; } = window.Tabs.Single(tab => tab.Id == screenId);
    private int started;
    internal bool Committed { get; private set; }

    internal async Task TransferAsync(
        Func<WorkspaceSnapshot, Task<WorkspaceAttachPlan>> plan,
        Func<WorkspaceTabSnapshot, IReadOnlyList<WorkspacePaneRestore>, Task> stage,
        Func<Task> release,
        Action commit,
        Func<Task> rollback)
    {
        if (Interlocked.Exchange(ref started, 1) != 0)
            throw new InvalidOperationException("The screen move has already started.");
        try
        {
            var info = new WorkspaceSnapshotInfo(Guid.NewGuid(), workspaceId, DateTimeOffset.UtcNow, null,
                WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion);
            var snapshot = new WorkspaceSnapshot(info,
                [window with { Tabs = [Screen], ActiveTabId = Screen.Id, ScreenLayout = null }]);
            var attachments = await plan(snapshot);
            RequireCompletePlan(attachments.Panes);
            await stage(Screen, attachments.Panes);
            await release();
            commit();
            Committed = true;
        }
        finally
        {
            if (!Committed) await rollback();
        }
    }

    private void RequireCompletePlan(IReadOnlyList<WorkspacePaneRestore> plans)
    {
        var remaining = PaneWorkspaceSnapshotMapper.EnumeratePanes(Screen.Root).ToDictionary(pane => pane.Id);
        foreach (var pane in plans)
        {
            if (pane.Status != WorkspaceRestoreStatus.AttachAvailable || pane.LiveAttachment is null ||
                !remaining.Remove(pane.PaneId, out var saved) || saved.Session != pane.LiveAttachment)
                throw new InvalidOperationException("The selected screen contains an unavailable terminal.");
        }
        if (remaining.Count > 0) throw new InvalidOperationException("The selected screen contains an unavailable terminal.");
    }
}
