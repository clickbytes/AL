using System.Runtime.CompilerServices;
using AL.Workspaces;

namespace AL.Desktop;

// The last complete state each window gave, for a save made while it cannot give a new one.
internal static class KnownWindowStates
{
    // Order tells which of two states is newer.
    internal sealed record Known(WorkspaceWindowSnapshot State, long Order);

    private static readonly ConditionalWeakTable<IWorkspaceWindow, Known> States = new();
    private static long captures;

    internal static WorkspaceWindowSnapshot? Capture(IWorkspaceWindow window)
    {
        var state = window.CaptureWindow();
        if (state is null) States.Remove(window);
        else States.AddOrUpdate(window, new(state, Interlocked.Increment(ref captures)));
        return state;
    }

    internal static Known? Last(IWorkspaceWindow window) =>
        States.TryGetValue(window, out var known) ? known : null;
}
