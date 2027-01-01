using System.Data.Common;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Save and restore commands, including the final save when this window leaves its workspace.</summary>
internal sealed class SnapshotCommands(WindowSnapshotWriter writer, IOpenWindows windows, INotices notices,
    IActivity activity, IDialogs dialogs, Func<bool> emptied, WorkspaceRestoreBatch batch)
{
    private bool Closing => windows.Own.Phases.IsClosing;

    internal void Configure(Func<Task> saved) => writer.ConfigureAutosave(
        failure => notices.Post($"Could not save the layout. {failure.Message}", NoticeSeverity.Failure), saved);

    internal async Task FlushAsync(bool savable, Func<bool> rememberLast)
    {
        var phases = windows.Own.Phases;
        // A clean workspace can be the last one used even if another layout was saved later.
        // Keep its complete multi-window snapshot when closing windows in succession.
        var remember = phases.MaySaveLayout && savable && windows.Own.Place.IsShown &&
            !windows.All.Any(w => w.Screens.Views.Count > 0) && rememberLast();
        var dirty = writer.StopAutosave();
        try
        {
            await writer.FlushAsync(dirty && phases.MaySaveLayout && savable, remember,
                mayWait: !phases.SystemShutsDown);
        }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Final layout save failed: {0}", failure.Message);
        }
    }

    internal async Task NameAndSaveAsync()
    {
        if (await WorkspaceSnapshotDialog.NameAsync(dialogs) is { } name)
            await SaveAsync(WorkspaceSnapshotKind.Named, name);
    }

    internal async Task<(Guid? Id, string Message, NoticeSeverity Severity)> SaveAsync(WorkspaceSnapshotKind kind, string? name)
    {
        if (Closing) return (null, "A layout cannot be saved right now. Try again shortly.", NoticeSeverity.Warning);
        try
        {
            using var saving = kind == WorkspaceSnapshotKind.Named ? activity.Begin("Saving layout…") : null;
            // A session whose last screen was closed saves that fact by itself, but has nothing to keep under a name.
            var id = kind == WorkspaceSnapshotKind.Named && emptied() &&
                windows.All.Where(w => w.Workspace.Id == windows.Own.Workspace.Id).All(w => w.Screens.Views.Count == 0)
                    ? null : await writer.SaveAsync(kind, name);
            if (id is null)
            {
                if (kind == WorkspaceSnapshotKind.Named) notices.Post("Open a session before saving a layout.", NoticeSeverity.Warning);
                return (null, "Open a session before saving a layout.", NoticeSeverity.Warning);
            }
            if (!Closing && kind == WorkspaceSnapshotKind.Named) notices.Post($"Saved layout “{name}”.", NoticeSeverity.Success);
            return (id, kind == WorkspaceSnapshotKind.Named ? $"Saved layout “{name}”." : "Layout saved.",
                NoticeSeverity.Success);
        }
        catch (Exception failure) when (IsFailure(failure))
        {
            if (!Closing) notices.Post($"Could not save the layout. {failure.Message}", NoticeSeverity.Failure);
            return (null, $"Could not save the layout. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    internal IReadOnlyList<WorkspacePaneRestore> Plan(WorkspaceSnapshot snapshot, Guid? paneId) =>
        WindowRestorePlanner.Plan(snapshot, paneId, windows.Own.Host);

    internal async Task<string> RestoreAsync(WorkspaceRestoreSelection selection)
    {
        try
        {
            if (Closing) return "The session is closing.";
            if (selection.Snapshot.Info.WorkspaceId != windows.Own.Workspace.Id) return "This layout belongs to another session.";
            using var restoring = activity.Begin("Restoring layout…");
            var plans = Plan(selection.Snapshot, selection.PaneId);
            await batch.OpenAsync(windows.Own.Workspace, selection, plans, () => Closing);
            return selection.PaneId is null ? "Layout restored." : "Pane restored.";
        }
        catch (Exception failure) when (IsFailure(failure))
        {
            var message = $"Could not open the saved layout. {failure.Message}";
            if (!Closing) notices.Post(message, NoticeSeverity.Failure);
            return message;
        }
    }

    internal static bool IsFailure(Exception failure) =>
        failure is DbException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}
