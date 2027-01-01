namespace AL.Desktop;

internal sealed class ProjectFolderChoices(ProjectMembership membership, ProjectUpdates updates, IDialogs dialogs,
    IWindowLife life, IActivity activity, INotices notices)
{
    internal async Task SetProjectFolderAsync(Guid project)
    {
        if (membership.Catalog is null) await updates.RefreshProjectsAsync();
        if (life.Ending || membership.Catalog?.Projects.FirstOrDefault(item => item.Id == project) is not { } named) return;
        try
        {
            var folder = await dialogs.PickFolderAsync($"Choose the folder of project {named.Name}");
            if (folder is null || life.Ending) return;
            await ChangeProjectFolderAsync(project, folder);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            if (!life.Ending) notices.Post("The folder picker is unavailable.", NoticeSeverity.Warning);
        }
    }

    /// <summary>A null folder clears it.</summary>
    internal async Task ChangeProjectFolderAsync(Guid project, string? folder)
    {
        if (life.Ending) return;
        var previous = membership.Folders.GetValueOrDefault(project);
        try
        {
            using var saving = activity.Begin("Saving project folder…");
            var updated = await Task.Run(() =>
            {
                ProjectFolders.Save(project, folder);
                return ProjectFolders.Load();
            });
            updates.FoldersChanged(updated);
            // Clearing asks nothing, so the notice offers the way back.
            if (!life.Ending) notices.Post(folder is null ? "Project folder cleared." : "Project folder saved.", NoticeSeverity.Success,
                folder is null && previous is not null
                    ? new NoticeAction("Undo", () => RestoreProjectFolderAsync(project, previous)) : null);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            if (!life.Ending) notices.Post(failure is InvalidDataException
                ? failure.Message : $"Could not save the project folder. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    // A folder that was set since then is newer than the undo, and stays.
    private async Task RestoreProjectFolderAsync(Guid project, string folder)
    {
        if (life.Ending) return;
        await updates.ReloadAfterChangeAsync();
        if (life.Ending) return;
        if (membership.Folders.ContainsKey(project))
            notices.Post("The project has a folder again, so nothing was changed.", NoticeSeverity.Information);
        else await ChangeProjectFolderAsync(project, folder);
    }
}
