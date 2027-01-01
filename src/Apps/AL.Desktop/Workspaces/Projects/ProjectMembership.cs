using AL.Workspaces;

namespace AL.Desktop;

/// <summary>One window's last project list. A late read cannot undo a change already applied by another window.</summary>
internal sealed class ProjectMembership(IOpenWindow owner, IRedraw redraw, Action refreshCpu)
{
    internal WorkspaceProjectCatalog? Catalog { get; private set; }
    internal IReadOnlyDictionary<Guid, string> Folders { get; private set; } = new Dictionary<Guid, string>();
    private int projectVersion;
    private int folderVersion;
    internal (int Projects, int Folders) Revision => (projectVersion, folderVersion);

    internal void Loaded((int Projects, int Folders) revision, WorkspaceProjectCatalog projects, IReadOnlyDictionary<Guid, string> folders)
    {
        if (owner.Phases.IsClosing) return;
        if (revision.Folders == folderVersion) Folders = folders;
        if (revision.Projects != projectVersion) return;
        Catalog = projects;
        redraw.Overview();
    }

    internal void Changed(WorkspaceProjectCatalog projects)
    {
        if (owner.Phases.IsClosing) return;
        var previous = ProjectFor(owner.Workspace.Id)?.DefaultCpuBasisPoints;
        projectVersion++;
        Catalog = projects;
        redraw.Overview();
        if (previous != ProjectFor(owner.Workspace.Id)?.DefaultCpuBasisPoints) refreshCpu();
    }

    internal void FoldersChanged(IReadOnlyDictionary<Guid, string> folders)
    {
        if (owner.Phases.IsClosing) return;
        folderVersion++;
        Folders = folders;
    }

    internal WorkspaceProject? ProjectFor(Guid session) =>
        Catalog?.Projects.FirstOrDefault(project =>
            project.Id == Catalog.Membership.GetValueOrDefault(session));

    internal IReadOnlyList<OverviewNode> GroupExplorerProjects(IReadOnlyList<OverviewNode> items)
    {
        if (Catalog is not { Projects.Count: > 0 } catalog) return items;
        var grouped = items.ToLookup(node => catalog.Membership.GetValueOrDefault(node.Owner.Workspace.Id));
        var result = new List<OverviewNode>();
        foreach (var project in catalog.Projects)
        {
            var members = grouped[project.Id].ToArray();
            result.Add(new(owner, Guid.Empty, null, project.Name, "Project", false,
                members.Count(node => node.Level == 0), ProjectId: project.Id));
            result.AddRange(members.Select(node => node with { Grouped = true }));
        }
        result.AddRange(grouped[Guid.Empty]);
        return result;
    }
}
