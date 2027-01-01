using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The screens that the person closed last in one window. Kept in memory only.</summary>
internal sealed class ClosedScreens
{
    internal const int Kept = 10;
    private readonly List<WorkspaceTabSnapshot> screens = [];

    internal int Count => screens.Count;

    internal void Add(WorkspaceTabSnapshot screen)
    {
        screens.Add(screen);
        if (screens.Count > Kept) screens.RemoveAt(0);
    }

    /// <summary>Removes and returns the screen closed last, or null.</summary>
    internal WorkspaceTabSnapshot? Take()
    {
        if (screens.Count == 0) return null;
        var last = screens[^1];
        screens.RemoveAt(screens.Count - 1);
        return last;
    }
}
