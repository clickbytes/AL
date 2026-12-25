using AL.Workspaces;

namespace AL.Desktop;

// Recheck open windows after storage and host I/O, before creating any new ones.
internal sealed class WorkspaceOpenCoordinator(
    Func<Guid, Task<(WorkspaceSnapshot? Snapshot, string? DisplayName)>> read,
    Func<Guid, bool> focusExisting,
    Func<WorkspaceSnapshot, Task<WorkspaceAttachPlan>> plan,
    Func<WorkspaceContext, WorkspaceSnapshot, WorkspaceAttachPlan, Func<bool>, Task<bool>> resume)
{
    internal async Task<string> OpenAsync(Guid id, Func<bool> canceled)
    {
        const string interrupted = "Opening the session was canceled.";
        const string success = "Session opened.";
        if (canceled()) return interrupted;
        if (focusExisting(id)) return success;

        var (snapshot, displayName) = await read(id);
        if (canceled()) return interrupted;
        if (focusExisting(id)) return success;
        // The next automatic save writes this context's marker over the latest layout's.
        var context = new WorkspaceContext(id)
        {
            DisplayName = displayName,
            SessionMarkerId = snapshot?.Windows[0].MarkerId
        };
        if (snapshot is null) return "No saved layout for this session.";

        var plans = await plan(snapshot);
        if (canceled()) return interrupted;
        if (focusExisting(id)) return success;
        var opened = await resume(context, snapshot, plans, canceled);
        return opened ? success : "Workspace closed.";
    }
}
