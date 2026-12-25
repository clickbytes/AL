using AL.Workspaces;

namespace AL.Desktop;

// A state can hold a window, screen or pane that another state holds too, for example a last known one
// from before a move. A layout stores each ID once, so the state that claims it first keeps it.
internal static class LayoutIdentities
{
    // The window without what is taken already; null when nothing of it is left.
    internal static WorkspaceWindowSnapshot? Claim(WorkspaceWindowSnapshot window, HashSet<Guid> taken)
    {
        if (!taken.Add(window.Id)) return null;
        var tabs = new List<WorkspaceTabSnapshot>();
        var layout = window.ScreenLayout;
        foreach (var tab in window.Tabs)
        {
            if (!taken.Contains(tab.Id) && Claim(tab.Root, taken) is { } root)
            {
                taken.Add(tab.Id);
                var active = root.EnumeratePanes().Any(pane => pane.Id == tab.ActivePaneId)
                    ? tab.ActivePaneId : root.EnumeratePanes().First().Id;
                tabs.Add(tab with { Root = root, ActivePaneId = active });
            }
            else if (WorkspaceScreenLayoutOperations.Leaves(layout).Contains(tab.Id))
                layout = WorkspaceScreenLayoutOperations.Collapse(layout, tab.Id);
        }
        // A window without screens of its own is a session whose screens were closed, and stays.
        if (tabs.Count == 0) return window.Tabs.Length == 0 ? window : null;
        var visible = WorkspaceScreenLayoutOperations.Leaves(layout).ToArray();
        var selected = tabs.Any(tab => tab.Id == window.ActiveTabId) ? window.ActiveTabId
            : visible.Length > 0 ? visible[0] : tabs[0].Id;
        return window with { Tabs = [.. tabs], ActiveTabId = selected, ScreenLayout = layout };
    }

    private static WorkspaceNodeSnapshot? Claim(WorkspaceNodeSnapshot node, HashSet<Guid> taken)
    {
        if (node is not WorkspaceSplitSnapshot split) return taken.Add(node.Id) ? node : null;
        var first = Claim(split.First, taken);
        var second = Claim(split.Second, taken);
        if (first is null) return second;
        if (second is null) return first;
        var id = taken.Add(split.Id) ? split.Id : Guid.NewGuid();
        return split with { Id = id, First = first, Second = second };
    }
}
