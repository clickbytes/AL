using AL.Workspaces;

namespace AL.Desktop;

internal sealed class SessionOperation
{
    internal bool Opening { get; set; }
}

internal interface IRestoreWindows
{
    Task<IReadOnlyList<IOpenWindow>> OpenAsync(WorkspaceContext context, WorkspaceRestoreSelection selection,
        IReadOnlyList<WorkspacePaneRestore> plans, Func<bool> canceled, bool resume = false, bool ownPlace = false);
}

/// <summary>Restores a saved layout or focuses the corresponding live session, with one operation per window.</summary>
internal sealed class CatalogOpening(CatalogWindows windows, SessionOperation gate, IWindowLife life, IActivity activity,
    WorkspaceToolHost pages, IRestoreWindows restore, Func<bool> firstScreenPending,
    Action closeReplaced, Func<Exception, bool> expected)
{
    internal async Task<string> RestoreSessionLayoutAsync(WorkspaceRestoreSelection selection)
    {
        var id = selection.Snapshot.Info.WorkspaceId;
        if (id == windows.Visible.Own.Workspace.Id) return await windows.Visible.Own.Parts.Sessions.Snapshots.Restore(selection);
        if (windows.Visible.All.FirstOrDefault(window => window.Workspace.Id == id && !window.Phases.IsRestoringLayout)
            is { } holder)
        {
            CatalogWindows.Focus(holder);
            return await holder.Parts.Sessions.Snapshots.Restore(selection);
        }
        if (life.Ending || gate.Opening) return "Another session operation is in progress.";
        gate.Opening = true;
        try
        {
            var (_, displayName) = await ReadWorkspaceAsync(id);
            var context = new WorkspaceContext(id)
            {
                DisplayName = displayName, SessionMarkerId = selection.Snapshot.Windows[0].MarkerId
            };
            if (selection.PaneId is null)
                return await ResumeWorkspaceAsync(context, selection.Snapshot,
                    await WindowRestorePlanner.ResumeAsync(selection.Snapshot), () => life.Ending)
                    ? "Layout restored." : "Session closed.";
            await restore.OpenAsync(context, selection,
                WindowRestorePlanner.Plan(selection.Snapshot, selection.PaneId, windows.Visible.Own.Host), () => life.Ending);
            closeReplaced();
            return "Pane restored.";
        }
        catch (Exception failure) when (expected(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            return $"Could not open the saved layout. {failure.Message}";
        }
        finally { gate.Opening = false; }
    }

    internal Task<string> OpenCatalogEntryAsync(Guid id) => OpenCatalogEntryAsync(id, static () => false);

    internal async Task<string> OpenCatalogEntryAsync(Guid id, Func<bool> canceled)
    {
        if (life.Ending || gate.Opening) return "Another session operation is in progress.";
        gate.Opening = true;
        try
        {
            using var opening = firstScreenPending() || pages.Current == "Sessions" ? null :
                activity.Begin("Opening session…");
            var coordinator = new WorkspaceOpenCoordinator(ReadWorkspaceAsync, FocusExisting,
                snapshot => WindowRestorePlanner.ResumeAsync(snapshot), ResumeWorkspaceAsync);
            return await coordinator.OpenAsync(id, () => life.Ending || canceled());
        }
        catch (Exception failure) when (expected(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            return $"Could not open session. {failure.Message}";
        }
        finally { gate.Opening = false; }
    }

    private static Task<(WorkspaceSnapshot? Snapshot, string? DisplayName)> ReadWorkspaceAsync(Guid id) =>
        Task.Run(() =>
        {
            var snapshot = WorkspaceStorage.Open().Latest(id);
            var entry = WorkspaceStorage.Catalog().Find(id);
            return (snapshot, entry is null ? null : SessionSummary.DisplayName(entry));
        });

    private bool FocusExisting(Guid id)
    {
        if (windows.Find(id) is not { } target) return false;
        CatalogWindows.Focus(target);
        return true;
    }

    private async Task<bool> ResumeWorkspaceAsync(WorkspaceContext context, WorkspaceSnapshot snapshot,
        WorkspaceAttachPlan plans, Func<bool> canceled)
    {
        var opened = await restore.OpenAsync(context,
            new WorkspaceRestoreSelection(snapshot, null), plans.Panes, canceled, resume: true,
            // The first window of the app opens the way the last session was closed.
            ownPlace: firstScreenPending());
        if (opened.FirstOrDefault(w => !w.Phases.IsClosing) is not { } target) return false;
        if (!canceled()) CatalogWindows.Focus(target);
        return true;
    }
}
