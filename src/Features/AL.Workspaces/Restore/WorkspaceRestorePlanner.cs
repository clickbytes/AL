namespace AL.Workspaces;

public enum WorkspaceRestoreStatus { Unbound, AttachAvailable, Closed, Interrupted, Unknown, OwnerChanged }

public sealed record WorkspaceOwnerInventory(Guid Generation, IReadOnlySet<Guid> LiveSessions,
    IReadOnlySet<Guid> ClosedSessions);

public sealed record WorkspacePaneRestore(Guid PaneId, string ProfileId, WorkspaceRestoreStatus Status,
    WorkspaceSessionLink? LiveAttachment);

public static class WorkspaceRestorePlanner
{
    /// <summary>Groups live observer candidates by owner generation and terminal ID.</summary>
    public static WorkspaceAttachPlan PlanAttachments(WorkspaceSnapshot snapshot, IReadOnlySet<string> profiles,
        IReadOnlySet<string> themes, WorkspaceOwnerInventory? owner, Guid? selectedPaneId = null) =>
        new(Plan(snapshot, profiles, themes, owner, selectedPaneId));

    /// <summary>Plans restore using a fresh inventory from the authenticated current owner.</summary>
    public static IReadOnlyList<WorkspacePaneRestore> Plan(WorkspaceSnapshot snapshot, IReadOnlySet<string> profiles,
        IReadOnlySet<string> themes, WorkspaceOwnerInventory? owner, Guid? selectedPaneId = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(themes);
        WorkspaceSnapshotValidation.Validate(snapshot);
        var result = new List<WorkspacePaneRestore>();
        foreach (var window in snapshot.Windows)
        {
            if (!themes.Contains(window.ThemeId)) throw new InvalidDataException("Snapshot theme is unavailable.");
            foreach (var pane in window.Tabs.SelectMany(tab => Panes(tab.Root)))
            {
                if (!profiles.Contains(pane.ProfileId)) throw new InvalidDataException("Snapshot profile is unavailable.");
                if (selectedPaneId is null || selectedPaneId == pane.Id)
                    result.Add(PlanPane(pane, owner));
            }
        }
        if (result.Count == 0) throw new InvalidDataException("Selected pane is absent from the snapshot.");
        return result.AsReadOnly();
    }

    private static WorkspacePaneRestore PlanPane(WorkspacePaneSnapshot pane, WorkspaceOwnerInventory? owner)
    {
        var link = pane.Session;
        var status = link switch
        {
            null => WorkspaceRestoreStatus.Unbound,
            _ when owner is null || owner.Generation == Guid.Empty => WorkspaceRestoreStatus.Unknown,
            _ when owner.Generation != link.OwnerGeneration => WorkspaceRestoreStatus.OwnerChanged,
            _ when owner.ClosedSessions.Contains(link.SessionId) => WorkspaceRestoreStatus.Closed,
            _ when owner.LiveSessions.Contains(link.SessionId) => WorkspaceRestoreStatus.AttachAvailable,
            _ => WorkspaceRestoreStatus.Interrupted
        };
        return new WorkspacePaneRestore(pane.Id, pane.ProfileId, status,
            status == WorkspaceRestoreStatus.AttachAvailable ? link : null);
    }

    private static IEnumerable<WorkspacePaneSnapshot> Panes(WorkspaceNodeSnapshot node) => node is WorkspacePaneSnapshot pane
        ? [pane] : Panes(((WorkspaceSplitSnapshot)node).First).Concat(Panes(((WorkspaceSplitSnapshot)node).Second));
}
