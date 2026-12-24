using AL.Workspaces;

namespace AL.Desktop;

// A saved layout holds a limited number of windows. One more would end all saves of the workspace.
internal static class WorkspaceWindowLimit
{
    internal static readonly string Message =
        $"A session can have at most {WorkspaceSnapshot.MaximumWindows} windows. Close one of its windows first.";

    // Ask before anything changes.
    internal static string? Refusal(WorkspaceContext workspace, int opening = 1) =>
        workspace.LayoutWindowCount + opening > WorkspaceSnapshot.MaximumWindows ? Message : null;
}
