using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ProjectParts Projects => field ??= new(Context, RefreshProjectCpuPolicy,
        () => PreferenceWindows().Append(this).Distinct().Select(window => window.Projects.Membership),
        IsMainSnapshotFailure, id => OpenAgentHistoryAsync(id), id => NewSessionAsync(id));

    private WorkspaceProjectCatalog? projectCatalog => Projects.Membership.Catalog;
    private IReadOnlyDictionary<Guid, string> projectFolders => Projects.Membership.Folders;
    private WorkspaceProject? ProjectFor(Guid session) => Projects.Membership.ProjectFor(session);
    private IReadOnlyList<OverviewNode> GroupExplorerProjects(IReadOnlyList<OverviewNode> items) =>
        Projects.Membership.GroupExplorerProjects(items);

    private Task RefreshProjectsAsync() => Projects.Updates.RefreshProjectsAsync();
    private Task NewProjectAsync() => Projects.Actions.NewProjectAsync();
    private Task RenameProjectAsync(Guid id) => Projects.Actions.RenameProjectAsync(id);
    private Task EditProjectCpuAsync(Guid id) => Projects.Actions.EditProjectCpuAsync(id);
    private Task MoveSessionToProjectAsync() => Projects.Actions.MoveSessionToProjectAsync();
    private Task RemoveSessionFromProjectAsync() => Projects.Actions.RemoveSessionFromProjectAsync();
    private Task DeleteProjectAsync(Guid id) => Projects.Actions.DeleteProjectAsync(id);
    private Task SetProjectFolderAsync(Guid id) => Projects.Folders.SetProjectFolderAsync(id);
    internal Task ChangeProjectFolderAsync(Guid id, string? folder) => Projects.Folders.ChangeProjectFolderAsync(id, folder);
    private IEnumerable<WorkspaceCommand> ProjectCommands() => Projects.Palette.Commands();
}
