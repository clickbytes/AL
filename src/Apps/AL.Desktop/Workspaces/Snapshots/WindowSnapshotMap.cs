using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

// View IDs last for a window. Snapshot IDs survive a resume and moves between windows.
internal sealed class WindowSnapshotMap
{
    private readonly Dictionary<Guid, Guid> snapshotTabIds = [];
    private readonly Dictionary<Guid, string> markers = [];
    internal Guid WindowId { get; set; } = Guid.NewGuid();

    internal void Add(Guid view, Guid saved) => snapshotTabIds.Add(view, saved);
    internal void Remove(Guid view) { snapshotTabIds.Remove(view); markers.Remove(view); }
    internal Guid? SavedId(Guid view) => snapshotTabIds.TryGetValue(view, out var saved) ? saved : null;
    internal string? MarkerId(Guid view) => markers.GetValueOrDefault(view);
    internal void SetMarkerId(Guid view, string? markerId)
    {
        if (markerId is null) markers.Remove(view);
        else markers[view] = markerId;
    }

    internal IEnumerable<Guid> SavedIds(WorkspaceTabs tabs) =>
        snapshotTabIds.Where(pair => tabs.FindView(pair.Key) is not null).Select(pair => pair.Value);

    internal WorkspaceScreenLayout? MapVisible(WorkspaceTabs tabs, WorkspaceScreenLayout original)
    {
        var ids = snapshotTabIds.Where(pair => tabs.FindView(pair.Key) is not null)
            .ToDictionary(pair => pair.Value, pair => pair.Key);
        return WorkspaceScreenLayoutOperations.Leaves(original).All(ids.ContainsKey)
            ? ScreenLayoutState.Map(original, id => ids[id]) : null;
    }

    internal WorkspaceWindowSnapshot? Capture(WorkspaceTabs tabs, IReadOnlyDictionary<Guid, WorkspaceLayout> layouts,
        IReadOnlyDictionary<Guid, string> screenNames, WorkspaceScreenLayout? root, Guid? displayedTab,
        WindowState state, string? theme, Func<WorkspacePane, PaneSnapshotBinding> metadata,
        string? sessionMarkerId = null, bool emptied = false)
    {
        var savedTabs = new List<WorkspaceTabSnapshot>();
        foreach (var id in snapshotTabIds.Keys.Where(id => tabs.FindView(id) is null).ToArray())
            Remove(id);
        foreach (var tab in tabs.Views)
        {
            if (!layouts.TryGetValue(tab.ViewId, out var layout) &&
                !WorkspaceLayout.TryRestore(new WorkspacePane(tab.ViewId, tab.SessionId), tab.ViewId, out layout))
                continue;
            if (!snapshotTabIds.TryGetValue(tab.ViewId, out var savedId))
                snapshotTabIds[tab.ViewId] = savedId = Guid.NewGuid();
            savedTabs.Add(PaneWorkspaceSnapshotMapper.CaptureTab(savedId, layout, metadata)
                with { DisplayName = screenNames.GetValueOrDefault(tab.ViewId), MarkerId = markers.GetValueOrDefault(tab.ViewId) });
        }
        var mode = state switch
        {
            WindowState.Maximized => WorkspaceWindowMode.Maximized,
            WindowState.FullScreen => WorkspaceWindowMode.FullScreen,
            _ => WorkspaceWindowMode.Normal
        };
        // Without screens the window says so only when the person closed them; otherwise it has nothing to say yet.
        if (savedTabs.Count == 0)
            return emptied ? new WorkspaceWindowSnapshot(WindowId, mode, theme, Guid.Empty, [], null, sessionMarkerId) : null;
        var active = displayedTab is { } viewed && snapshotTabIds.TryGetValue(viewed, out var activeId)
            ? activeId : savedTabs[0].Id;
        var visible = root is { } tree && WorkspaceScreenLayoutOperations.Leaves(tree).All(snapshotTabIds.ContainsKey)
            ? ScreenLayoutState.Map(tree, id => snapshotTabIds[id]) : new WorkspaceScreenLeaf(active);
        return new WorkspaceWindowSnapshot(WindowId, mode, theme, active, savedTabs.ToArray(), visible, sessionMarkerId);
    }
}
