namespace AL.Workspaces;

public sealed record WorkspaceAttachGroup(WorkspaceSessionLink Link, IReadOnlyList<Guid> PaneIds);

public sealed class WorkspaceAttachPlan
{
    internal WorkspaceAttachPlan(IReadOnlyList<WorkspacePaneRestore> panes)
    {
        Panes = panes;
        Groups = Array.AsReadOnly(panes.Where(pane => pane.LiveAttachment is not null)
            .GroupBy(pane => pane.LiveAttachment!)
            .Select(group => new WorkspaceAttachGroup(group.Key, Array.AsReadOnly(group.Select(pane => pane.PaneId).ToArray())))
            .ToArray());
    }

    public IReadOnlyList<WorkspacePaneRestore> Panes { get; }
    public IReadOnlyList<WorkspaceAttachGroup> Groups { get; }
}
