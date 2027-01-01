using AL.Workspaces;

namespace AL.Desktop;

// A read-only projection of the two split trees. Screen dividers have no pane split
// identity and must never be used for resizing or persisted as part of a screen.
internal static class VisiblePanes
{
    internal static WorkspaceNode? Project(WorkspaceScreenLayout? visible, IReadOnlyDictionary<Guid, WorkspaceLayout> layouts)
    {
        if (visible is WorkspaceScreenLeaf leaf) return layouts.GetValueOrDefault(leaf.ScreenId)?.Root;
        if (visible is not WorkspaceScreenSplit split ||
            Project(split.First, layouts) is not { } first || Project(split.Second, layouts) is not { } second)
            return null;
        return new WorkspaceSplit(Guid.Empty,
            split.Axis == WorkspaceSplitAxis.Horizontal ? WorkspaceAxis.Horizontal : WorkspaceAxis.Vertical,
            split.FirstPercent, first, second);
    }

    internal static Guid? Cycle(WorkspaceNode root, Guid from, bool previous)
    {
        var order = PaneGeometry.Rectangles(root).OrderBy(entry => entry.Value.Top)
            .ThenBy(entry => entry.Value.Left).Select(entry => entry.Key).ToArray();
        int at = Array.IndexOf(order, from);
        if (at < 0 || order.Length < 2) return null;
        return order[(at + (previous ? -1 : 1) + order.Length) % order.Length];
    }
}
