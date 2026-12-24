using System.Runtime.CompilerServices;
using AL.Workspaces;

namespace AL.Desktop;

// The last complete state each window gave, for a save made while it cannot give a new one.
internal static class KnownWindowStates
{
    private static readonly ConditionalWeakTable<IWorkspaceWindow, WorkspaceWindowSnapshot> States = new();

    internal static WorkspaceWindowSnapshot? Capture(IWorkspaceWindow window)
    {
        var state = window.CaptureWindow();
        if (state is null) States.Remove(window);
        else States.AddOrUpdate(window, state);
        return state;
    }

    internal static WorkspaceWindowSnapshot? Last(IWorkspaceWindow window) =>
        States.TryGetValue(window, out var state) ? state : null;
}
