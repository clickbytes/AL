using AL.Workspaces;

namespace AL.Desktop;

internal static class RecipeLayout
{
    internal static WorkspaceWindowSnapshot[] Fresh(WorkspaceWindowSnapshot[] windows,
        Action<WorkspacePaneSnapshot, Guid> pane, Action<WorkspaceTabSnapshot, Guid> screen)
    {
        var ids = new Dictionary<Guid, Guid>();
        Guid FreshId(Guid source)
        {
            if (source == Guid.Empty) return Guid.Empty;
            if (!ids.TryGetValue(source, out var value)) ids.Add(source, value = Guid.NewGuid());
            return value;
        }

        return windows.Select(window => window with
        {
            Id = FreshId(window.Id),
            ActiveTabId = FreshId(window.ActiveTabId),
            ScreenLayout = window.ScreenLayout is null ? null : ScreenLayoutState.Map(window.ScreenLayout, FreshId),
            Tabs = window.Tabs.Select(tab =>
            {
                var id = FreshId(tab.Id);
                screen(tab, id);
                return tab with { Id = id, ActivePaneId = FreshId(tab.ActivePaneId), Root = Node(tab.Root) };
            }).ToArray()
        }).ToArray();

        WorkspaceNodeSnapshot Node(WorkspaceNodeSnapshot node)
        {
            var id = FreshId(node.Id);
            if (node is WorkspaceSplitSnapshot split)
                return new WorkspaceSplitSnapshot(id, split.Axis, split.FirstPercent, Node(split.First), Node(split.Second));
            var source = (WorkspacePaneSnapshot)node;
            pane(source, id);
            // Whitelist only reusable settings. Never import an attachment, process, host, SSH destination or run.
            return new WorkspacePaneSnapshot(id, WindowRestorePlanner.NormalizeProfile(source.ProfileId),
                FontSizeDip: source.FontSizeDip, DisplayName: source.DisplayName, AgentProfileId: source.AgentProfileId);
        }
    }

    internal static WorkspaceWindowSnapshot[] Edit(WorkspaceWindowSnapshot[] windows,
        Func<WorkspacePaneSnapshot, WorkspacePaneSnapshot> update)
    {
        WorkspaceNodeSnapshot Node(WorkspaceNodeSnapshot node) => node is WorkspaceSplitSnapshot split
            ? split with { First = Node(split.First), Second = Node(split.Second) }
            : update((WorkspacePaneSnapshot)node);
        return windows.Select(window => window with
        {
            Tabs = window.Tabs.Select(tab => tab with { Root = Node(tab.Root) }).ToArray()
        }).ToArray();
    }
}
