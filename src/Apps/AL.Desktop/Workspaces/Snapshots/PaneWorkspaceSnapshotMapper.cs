using AL.Workspaces;

namespace AL.Desktop;

internal readonly record struct PaneSnapshotBinding(string ProfileId, string? WorkingDirectoryId, int? FontSizeDip,
    Guid? OwnerGeneration, WorkspaceSessionLink? SavedSession = null, string? DisplayName = null,
    Guid? ConnectionProfileId = null, string? ConnectionDestination = null);

internal static class PaneWorkspaceSnapshotMapper
{
    internal static WorkspaceSnapshot Capture(WorkspaceSnapshotInfo info, Guid windowId, Guid tabId,
        WorkspaceWindowMode mode, string themeId, WorkspaceLayout layout, Func<WorkspacePane, PaneSnapshotBinding> metadata)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(metadata);
        return new WorkspaceSnapshot(info,
        [
            new WorkspaceWindowSnapshot(windowId, mode, themeId, tabId,
                [CaptureTab(tabId, layout, metadata)])
        ]);
    }

    internal static WorkspaceTabSnapshot CaptureTab(Guid tabId, WorkspaceLayout layout,
        Func<WorkspacePane, PaneSnapshotBinding> metadata) =>
        new(tabId, layout.ActivePaneId, CaptureNode(layout.Root, metadata));

    internal static IEnumerable<WorkspacePaneSnapshot> EnumeratePanes(WorkspaceNodeSnapshot node) =>
        node is WorkspacePaneSnapshot pane ? [pane] :
            EnumeratePanes(((WorkspaceSplitSnapshot)node).First).Concat(EnumeratePanes(((WorkspaceSplitSnapshot)node).Second));

    internal static WorkspaceLayout Restore(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> plans)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(plans);
        var byPane = new Dictionary<Guid, WorkspacePaneRestore>();
        foreach (var plan in plans)
            if (!byPane.TryAdd(plan.PaneId, plan)) throw new InvalidDataException("Duplicate pane restore plan.");
        var root = RestoreNode(tab.Root, byPane, 0);
        return WorkspaceLayout.TryRestore(root, tab.ActivePaneId, out var layout)
            ? layout : throw new InvalidDataException("Invalid workspace layout.");
    }

    private static WorkspaceNodeSnapshot CaptureNode(WorkspaceNode node, Func<WorkspacePane, PaneSnapshotBinding> metadata)
    {
        if (node is WorkspaceSplit split)
            return new WorkspaceSplitSnapshot(split.SplitId,
                split.Axis == WorkspaceAxis.Horizontal ? WorkspaceSplitAxis.Horizontal : WorkspaceSplitAxis.Vertical,
                split.FirstPercent, CaptureNode(split.First, metadata), CaptureNode(split.Second, metadata));

        var pane = (WorkspacePane)node;
        var binding = metadata(pane);
        WorkspaceSessionLink? link = pane.SessionId is { } session && binding.OwnerGeneration is { } generation && generation != Guid.Empty
            ? new WorkspaceSessionLink(generation, session) : binding.SavedSession;
        return new WorkspacePaneSnapshot(pane.PaneId, binding.ProfileId, binding.WorkingDirectoryId, binding.FontSizeDip,
            link, binding.DisplayName, binding.ConnectionProfileId, binding.ConnectionDestination);
    }

    private static WorkspaceNode RestoreNode(WorkspaceNodeSnapshot node, IReadOnlyDictionary<Guid, WorkspacePaneRestore> plans,
        int depth)
    {
        if (depth >= WorkspaceLayout.MaximumPanes) throw new InvalidDataException("Workspace layout is too deep.");
        return node switch
        {
            WorkspaceSplitSnapshot split => new WorkspaceSplit(split.Id, split.Axis switch
            {
                WorkspaceSplitAxis.Horizontal => WorkspaceAxis.Horizontal,
                WorkspaceSplitAxis.Vertical => WorkspaceAxis.Vertical,
                _ => throw new InvalidDataException("Invalid workspace split axis.")
            }, split.FirstPercent, RestoreNode(split.First, plans, depth + 1), RestoreNode(split.Second, plans, depth + 1)),
            WorkspacePaneSnapshot pane => RestorePane(pane, plans),
            _ => throw new InvalidDataException("Invalid workspace node.")
        };
    }

    private static WorkspacePane RestorePane(WorkspacePaneSnapshot pane, IReadOnlyDictionary<Guid, WorkspacePaneRestore> plans)
    {
        if (!plans.TryGetValue(pane.Id, out var plan) || plan.ProfileId != pane.ProfileId)
            throw new InvalidDataException("Missing or inconsistent pane restore plan.");
        if (plan.Status != WorkspaceRestoreStatus.AttachAvailable)
            return new WorkspacePane(pane.Id, null);
        if (plan.LiveAttachment is not { } link || link != pane.Session || link.OwnerGeneration == Guid.Empty || link.SessionId == Guid.Empty)
            throw new InvalidDataException("Live pane restore plan does not match the saved session binding.");
        return new WorkspacePane(pane.Id, link.SessionId);
    }
}
