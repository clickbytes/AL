using AL.Workspaces;

namespace AL.Desktop;

// A saved layout holds a limited number of windows. One more would end all saves of the workspace.
// Every open window counts, because an empty one can receive a screen.
internal static class WorkspaceWindowLimit
{
    internal static readonly string Message =
        $"A session can have at most {WorkspaceSnapshot.MaximumWindows} windows. Close one of its windows first.";

    // Ask before anything changes, and again before a new window shows.
    // A restore names the empty window that it closes when it needs the room.
    internal static string? Refusal(WorkspaceContext workspace, int opening = 1, IWorkspaceWindow? replaced = null)
    {
        var open = workspace.OpenWindowCount;
        if (replaced is { CanBeReplaced: true }) open--;
        return open + opening > WorkspaceSnapshot.MaximumWindows ? Message : null;
    }

    internal static IWorkspaceWindow? Replaceable(WorkspaceContext workspace) =>
        // The active one is normally where the user started the restore.
        workspace.OpenWindows.Where(window => window.CanBeReplaced)
            .OrderByDescending(window => window is Avalonia.Controls.Window { IsActive: true }).FirstOrDefault();
}
