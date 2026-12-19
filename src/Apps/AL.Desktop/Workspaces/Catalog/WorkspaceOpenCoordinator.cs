using AL.Workspaces;

namespace AL.Desktop;

// Recheck open windows after storage and host I/O, before creating any new ones.
internal sealed class WorkspaceOpenCoordinator(
    Func<Guid, bool, Task<(WorkspaceSnapshot? Snapshot, string? DisplayName)>> read,
    Func<Guid, bool, bool> focusExisting,
    Action<WorkspaceContext> openHistory,
    Func<WorkspaceSnapshot, Task<WorkspaceAttachPlan>> plan,
    Func<WorkspaceContext, WorkspaceSnapshot, WorkspaceAttachPlan, Func<bool>, Task<bool>> resume)
{
    internal async Task<string> OpenAsync(Guid id, bool history, Func<bool> canceled)
    {
        const string interrupted = "Opening the session was canceled.";
        var success = history ? "Opened saved layouts." : "Session opened.";
        if (canceled()) return interrupted;
        if (focusExisting(id, history)) return success;

        var (snapshot, displayName) = await read(id, history);
        if (canceled()) return interrupted;
        if (focusExisting(id, history)) return success;
        var context = new WorkspaceContext(id) { DisplayName = displayName };
        if (history)
        {
            openHistory(context);
            return success;
        }
        if (snapshot is null) return "No compatible layout is available. Open Saved layouts to inspect the history.";

        var plans = await plan(snapshot);
        if (canceled()) return interrupted;
        if (focusExisting(id, false)) return success;
        var opened = await resume(context, snapshot, plans, canceled);
        return opened ? success : "Workspace closed.";
    }
}
