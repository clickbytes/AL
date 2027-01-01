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

    private async Task<bool> ChangeProjectsAsync(Action<WorkspaceProjectStore> change)
    {
        if (closing) return false;
        try
        {
            using var saving = statusBar.Activity.Begin("Saving project…");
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
            return true;
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) || failure is ArgumentException)
        {
            if (!closing) Notify($"Could not update projects. {failure.Message}", NoticeSeverity.Failure);
            return false;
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
        var memory = AssistantService.Shared;
        long? decisions = null;
        try { decisions = await memory.CountDecisionsAsync(project); }
        catch (Exception failure) when (AssistantOptions.Expected(failure)) { }
        if (closing || !await ConfirmationDialog.ShowAsync(this, DialogTheme, "Delete project",
                ProjectDeletion.Question(decisions), "Delete project", ConfirmationKind.Destructive) ||
            !await ChangeProjectsAsync(store => store.Delete(project))) return;
        try { await memory.ForgetProjectAsync(project); }
        catch (Exception failure) when (AssistantOptions.Expected(failure))
        {
            if (!closing) Notify($"The project is deleted, but its Ask AL memory is not. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    private IEnumerable<WorkspaceCommand> ProjectCommands()
    {
        yield return new("New project…", "", NewProjectAsync, "create folder", PaletteCategory.Project, Id: "project.create");
        var project = ProjectFor(Workspace.Id);
        var id = project?.Id ?? Guid.Empty;
        var name = project?.Name ?? "";
        yield return new(project is null ? "Assign session to project…" : "Move session to project…",
            "", MoveSessionToProjectAsync, "project membership", PaletteCategory.Session,
            UnavailableReason: projectCatalog is { Projects.Count: > 0 } ? null : "No project exists yet",
            Id: "project.assign");
        var none = project is null ? CommandAvailability.NoProject : null;
        yield return new("Rename project…", "", () => RenameProjectAsync(id), name, PaletteCategory.Project, name,
            none, "project.rename");
        yield return new("Set project folder…", "", () => SetProjectFolderAsync(id), name, PaletteCategory.Project, name,
            none, "project.folder.set");
        yield return new("Clear project folder", "", () => ChangeProjectFolderAsync(id, null), name,
            PaletteCategory.Project, name,
            none ?? (projectFolders.ContainsKey(id) ? null : "The project has no folder"), "project.folder.clear");
        yield return new("Agent history of this project…", "", () => OpenAgentHistoryAsync(id), $"agents {name}",
            PaletteCategory.Project, name, none, "project.agents");
        yield return new("New session in project…", "", () => NewSessionAsync(id), name,
            PaletteCategory.Session, UnavailableReason: none, Id: "project.session.create");
        yield return new("Remove session from project", "", RemoveSessionFromProjectAsync, name,
            PaletteCategory.Session, UnavailableReason: none, Id: "project.unassign");
        yield return new("CPU limit for this project…", "", () => EditProjectCpuAsync(id), $"default {name}",
            PaletteCategory.Project, name, none, "project.cpu.default");
    }
}
