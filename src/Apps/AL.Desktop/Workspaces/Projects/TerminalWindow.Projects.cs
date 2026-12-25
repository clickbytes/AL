using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceProjectCatalog? projectCatalog;
    private bool projectRefreshPending;

    private async Task RefreshProjectsAsync()
    {
        if (closing || projectRefreshPending) return;
        projectRefreshPending = true;
        try
        {
            (projectCatalog, projectFolders) = await Task.Run(() =>
                (WorkspaceStorage.Projects().Load(), ProjectFolders.Load()));
            if (!closing) UpdateScreenOverview();
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure) || IsMainSnapshotFailure(failure))
        {
            if (!closing) Notify($"Could not load projects. {failure.Message}", NoticeSeverity.Failure);
        }
        finally { projectRefreshPending = false; }
    }

    private IReadOnlyList<OverviewNode> GroupExplorerProjects(IReadOnlyList<OverviewNode> items)
    {
        if (projectCatalog is not { Projects.Count: > 0 } catalog) return items;
        var grouped = items.ToLookup(node => catalog.Membership.GetValueOrDefault(node.Owner.Workspace.Id));
        var result = new List<OverviewNode>();
        foreach (var project in catalog.Projects)
        {
            var members = grouped[project.Id].ToArray();
            result.Add(new(this, Guid.Empty, null, project.Name, "Project", false,
                members.Count(node => node.Level == 0), ProjectId: project.Id));
            result.AddRange(members.Select(node => node with { Grouped = true }));
        }
        result.AddRange(grouped[Guid.Empty]);
        return result;
    }

    private async Task ChangeProjectsAsync(Action<WorkspaceProjectStore> change)
    {
        if (closing) return;
        try
        {
            var updated = await Task.Run(() =>
            {
                var store = WorkspaceStorage.Projects();
                change(store);
                return store.Load();
            });
            foreach (var window in PreferenceWindows().Append(this).Distinct())
            {
                if (window.closing) continue;
                var previousDefault = window.ProjectFor(window.Workspace.Id)?.DefaultCpuBasisPoints;
                window.projectCatalog = updated;
                window.UpdateScreenOverview();
                if (previousDefault != window.ProjectFor(window.Workspace.Id)?.DefaultCpuBasisPoints)
                    window.RefreshProjectCpuPolicy();
            }
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) || failure is ArgumentException)
        {
            if (!closing) Notify($"Could not update projects. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    internal Task CreateProjectSessionAsync(Guid project) => NewSessionAsync(project);

    private async Task NewProjectAsync()
    {
        var name = await WorkspaceSnapshotDialog.NameAsync(this, "New project", "Project name", "Create");
        if (name is not null) await ChangeProjectsAsync(store => store.Create(name));
    }

    private WorkspaceProject? ProjectFor(Guid session) =>
        projectCatalog?.Projects.FirstOrDefault(project =>
            project.Id == projectCatalog.Membership.GetValueOrDefault(session));

    private async Task RenameProjectAsync(Guid id)
    {
        if (projectCatalog?.Projects.FirstOrDefault(project => project.Id == id) is not { } project) return;
        var name = await WorkspaceSnapshotDialog.NameAsync(this, "Rename project", "Project name", "Rename", project.Name);
        if (name is not null) await ChangeProjectsAsync(store => store.Rename(id, name));
    }

    private async Task EditProjectCpuAsync(Guid id)
    {
        if (projectCatalog?.Projects.FirstOrDefault(project => project.Id == id) is not { } project) return;
        var initial = project.DefaultCpuBasisPoints is int cpu
            ? (cpu / 100m).ToString(System.Globalization.CultureInfo.CurrentCulture) : "inherit";
        var value = await WorkspaceSnapshotDialog.NameAsync(this, "Default CPU limit per terminal",
            "Percent of host CPU, or inherit", "Save", initial);
        if (value is null) return;
        if (value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            await ChangeProjectsAsync(store => store.SetDefaultCpu(id, null));
            return;
        }
        var maximum = AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
        if (decimal.TryParse(value, out var percent) && percent >= 0.01m && percent <= maximum / 100m &&
            percent * 100 == decimal.Truncate(percent * 100))
            await ChangeProjectsAsync(store => store.SetDefaultCpu(id, (int)(percent * 100)));
        else Notify($"Enter 0.01 to {maximum / 100m}% of host CPU, or inherit.", NoticeSeverity.Warning);
    }

    private async Task MoveSessionToProjectAsync()
    {
        if (projectCatalog is null) await RefreshProjectsAsync();
        if (closing || projectCatalog is not { Projects.Count: > 0 } catalog) return;
        var workspace = Workspace.Id;
        var name = Workspace.DisplayName;
        var choices = new StackPanel { Spacing = 6, Margin = new Thickness(12) };
        var dialog = new Window
        {
            Title = "Move session to project", Width = 340, SizeToContent = SizeToContent.Height,
            Content = new ScrollEdgeShadows(new ScrollViewer { MaxHeight = 340, Content = choices })
        };
        var current = catalog.Membership.GetValueOrDefault(workspace);
        foreach (var project in catalog.Projects.Where(project => project.Id != current))
        {
            var choice = WorkspaceButtonStyle.CreateThemed(project.Name, WorkspaceButtonVariant.Secondary, DialogTheme);
            choice.Click += (_, _) => CloseAlDialog(dialog, project.Id);
            choices.Children.Add(choice);
        }
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, DialogTheme);
        cancel.Click += (_, _) => CloseAlDialog(dialog);
        choices.Children.Add(cancel);
        var selected = await ShowAlDialogAsync<Guid?>(dialog, () => ((Control)choices.Children[0]).Focus());
        if (selected is Guid id) await ChangeProjectsAsync(store => store.Assign(workspace, id, name));
    }

    // Asks nothing, so the notice offers the way back.
    private async Task RemoveSessionFromProjectAsync()
    {
        var workspace = Workspace.Id;
        var name = Workspace.DisplayName;
        if (ProjectFor(workspace)?.Id is not Guid previous) return;
        await ChangeProjectsAsync(store => store.Assign(workspace, null));
        if (closing || ProjectFor(workspace) is not null) return;
        Notify("Session removed from the project.", NoticeSeverity.Success, new NoticeAction("Undo", () =>
            closing ? Task.CompletedTask : ChangeProjectsAsync(store =>
            {
                // A project that was chosen since then is newer than the undo, and stays.
                var catalog = store.Load();
                if (catalog.Membership.GetValueOrDefault(workspace) == Guid.Empty &&
                    catalog.Projects.Any(project => project.Id == previous))
                    store.Assign(workspace, previous, name);
            })));
    }

    private async Task DeleteProjectAsync(Guid project)
    {
        if (await ConfirmationDialog.ShowAsync(this, DialogTheme, "Delete project",
            "Delete this project and move its sessions to Unassigned?", "Delete project", ConfirmationKind.Destructive))
            await ChangeProjectsAsync(store => store.Delete(project));
    }

    private IEnumerable<WorkspaceCommand> ProjectCommands()
    {
        yield return new("New project…", "", NewProjectAsync, "create folder", PaletteCategory.Project, Id: "project.create");
        if (projectCatalog is { Projects.Count: > 0 })
            yield return new(ProjectFor(Workspace.Id) is null ? "Assign session to project…" : "Move session to project…",
                "", MoveSessionToProjectAsync, "project membership", PaletteCategory.Session, Id: "project.assign");
        if (ProjectFor(Workspace.Id) is not { } project) yield break;
        yield return new("Rename project…", "", () => RenameProjectAsync(project.Id), project.Name, PaletteCategory.Project, project.Name, Id: "project.rename");
        yield return new("Set project folder…", "", () => SetProjectFolderAsync(project.Id), project.Name,
            PaletteCategory.Project, project.Name, Id: "project.folder.set");
        if (projectFolders.ContainsKey(project.Id))
            yield return new("Clear project folder", "", () => ChangeProjectFolderAsync(project.Id, null), project.Name,
                PaletteCategory.Project, project.Name, Id: "project.folder.clear");
        yield return new("Agents in project…", "", () => OpenAgentHistoryAsync(project.Id), project.Name,
            PaletteCategory.Project, project.Name, Id: "project.agents");
        yield return new("New session in project…", "", () => NewSessionAsync(project.Id), project.Name,
            PaletteCategory.Session, Id: "project.session.create");
        yield return new("Remove session from project", "", RemoveSessionFromProjectAsync, project.Name,
            PaletteCategory.Session, Id: "project.unassign");
        yield return new("Open resources for project session…", "", OpenBudgetsAsync, "project resources",
            PaletteCategory.Project, $"{project.Name} / {PaletteSessionLabel()}", Id: "project.resources");
        yield return new("Edit project CPU default…", "", () => EditProjectCpuAsync(project.Id), project.Name,
            PaletteCategory.Project, project.Name, Id: "project.cpu.default");
    }
}
