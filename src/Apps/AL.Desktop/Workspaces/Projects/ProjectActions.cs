using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class ProjectActions(ProjectMembership membership, ProjectUpdates updates, WorkspaceContext session,
    IWindowLife life, IDialogs dialogs, INotices notices, AssistantService memory, ThemeBrushes brushes, Func<int?> defaultCpu)
{
    internal async Task NewProjectAsync()
    {
        var name = await WorkspaceSnapshotDialog.NameAsync(dialogs, "New project", "Project name", "Create");
        if (name is not null) await updates.ChangeProjectsAsync(store => store.Create(name));
    }

    internal async Task RenameProjectAsync(Guid id)
    {
        if (membership.Catalog?.Projects.FirstOrDefault(project => project.Id == id) is not { } project) return;
        var name = await WorkspaceSnapshotDialog.NameAsync(dialogs, "Rename project", "Project name", "Rename", project.Name);
        if (name is not null) await updates.ChangeProjectsAsync(store => store.Rename(id, name));
    }

    internal async Task EditProjectCpuAsync(Guid id)
    {
        if (membership.Catalog?.Projects.FirstOrDefault(project => project.Id == id) is not { } project) return;
        var chosen = await ProjectCpuDialog.ShowAsync(dialogs, project.DefaultCpuBasisPoints, defaultCpu(),
            brushes.Surface, brushes.Text, brushes.Muted, brushes.Border);
        if (chosen is not null) await updates.ChangeProjectsAsync(store => store.SetDefaultCpu(id, chosen.BasisPoints));
    }

    internal async Task MoveSessionToProjectAsync()
    {
        if (membership.Catalog is null) await updates.RefreshProjectsAsync();
        if (life.Ending || membership.Catalog is not { Projects.Count: > 0 } catalog) return;
        var workspace = session.Id;
        var name = session.DisplayName;
        var choices = new StackPanel { Spacing = 6, Margin = new Thickness(12) };
        var dialog = new Window
        {
            Title = "Move session to project", Width = 340, SizeToContent = SizeToContent.Height,
            Content = new ScrollEdgeShadows(new ScrollViewer { MaxHeight = 340, Content = choices })
        };
        var current = catalog.Membership.GetValueOrDefault(workspace);
        foreach (var project in catalog.Projects.Where(project => project.Id != current))
        {
            var choice = WorkspaceButtonStyle.CreateThemed(project.Name, WorkspaceButtonVariant.Secondary, dialogs.Theme);
            choice.Click += (_, _) => dialogs.Close(dialog, project.Id);
            choices.Children.Add(choice);
        }
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, dialogs.Theme);
        cancel.Click += (_, _) => dialogs.Close(dialog);
        choices.Children.Add(cancel);
        var selected = await dialogs.ShowAsync<Guid?>(dialog, () => ((Control)choices.Children[0]).Focus());
        if (selected is Guid id) await updates.ChangeProjectsAsync(store => store.Assign(workspace, id, name));
    }

    // Asks nothing, so the notice offers the way back.
    internal async Task RemoveSessionFromProjectAsync()
    {
        var workspace = session.Id;
        var name = session.DisplayName;
        if (membership.ProjectFor(workspace)?.Id is not Guid previous) return;
        await updates.ChangeProjectsAsync(store => store.Assign(workspace, null));
        if (life.Ending || membership.ProjectFor(workspace) is not null) return;
        notices.Post("Session removed from the project.", NoticeSeverity.Success, new NoticeAction("Undo", () =>
            life.Ending ? Task.CompletedTask : updates.ChangeProjectsAsync(store =>
            {
                // A project that was chosen since then is newer than the undo, and stays.
                var catalog = store.Load();
                if (catalog.Membership.GetValueOrDefault(workspace) == Guid.Empty &&
                    catalog.Projects.Any(project => project.Id == previous))
                    store.Assign(workspace, previous, name);
            })));
    }

    internal async Task DeleteProjectAsync(Guid project)
    {
        long? decisions = null;
        try { decisions = await memory.CountDecisionsAsync(project); }
        catch (Exception failure) when (AssistantOptions.Expected(failure)) { }
        if (life.Ending || !await dialogs.ConfirmAsync("Delete project",
                ProjectDeletion.Question(decisions), "Delete project", ConfirmationKind.Destructive) ||
            !await updates.ChangeProjectsAsync(store => store.Delete(project))) return;
        try { await memory.ForgetProjectAsync(project); }
        catch (Exception failure) when (AssistantOptions.Expected(failure))
        {
            if (!life.Ending) notices.Post($"The project is deleted, but its Ask AL memory is not. {failure.Message}", NoticeSeverity.Failure);
        }
    }
}
