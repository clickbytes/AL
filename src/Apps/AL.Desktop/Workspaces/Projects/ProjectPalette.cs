namespace AL.Desktop;

internal sealed class ProjectPalette(ProjectMembership membership, WorkspaceContext session, ProjectActions actions,
    ProjectFolderChoices folders, Func<Guid, Task> history, Func<Guid, Task> create)
{
    internal IEnumerable<WorkspaceCommand> Commands()
    {
        yield return new("New project…", "", actions.NewProjectAsync, "create folder", PaletteCategory.Project, Id: "project.create");
        var project = membership.ProjectFor(session.Id);
        var id = project?.Id ?? Guid.Empty;
        var name = project?.Name ?? "";
        yield return new(project is null ? "Assign session to project…" : "Move session to project…",
            "", actions.MoveSessionToProjectAsync, "project membership", PaletteCategory.Session,
            UnavailableReason: membership.Catalog is { Projects.Count: > 0 } ? null : "No project exists yet",
            Id: "project.assign");
        var none = project is null ? CommandAvailability.NoProject : null;
        yield return new("Rename project…", "", () => actions.RenameProjectAsync(id), name, PaletteCategory.Project, name,
            none, "project.rename");
        yield return new("Set project folder…", "", () => folders.SetProjectFolderAsync(id), name, PaletteCategory.Project, name,
            none, "project.folder.set");
        yield return new("Clear project folder", "", () => folders.ChangeProjectFolderAsync(id, null), name,
            PaletteCategory.Project, name,
            none ?? (membership.Folders.ContainsKey(id) ? null : "The project has no folder"), "project.folder.clear");
        yield return new("Agent history of this project…", "", () => history(id), $"agents {name}",
            PaletteCategory.Project, name, none, "project.agents");
        yield return new("New session in project…", "", () => create(id), name,
            PaletteCategory.Session, UnavailableReason: none, Id: "project.session.create");
        yield return new("Remove session from project", "", actions.RemoveSessionFromProjectAsync, name,
            PaletteCategory.Session, UnavailableReason: none, Id: "project.unassign");
        yield return new("CPU limit for this project…", "", () => actions.EditProjectCpuAsync(id), $"default {name}",
            PaletteCategory.Project, name, none, "project.cpu.default");
    }
}
