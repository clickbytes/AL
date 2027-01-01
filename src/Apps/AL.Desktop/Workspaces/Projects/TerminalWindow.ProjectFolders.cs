namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private IReadOnlyDictionary<Guid, string> projectFolders = new Dictionary<Guid, string>();

    private async Task SetProjectFolderAsync(Guid project)
    {
        if (projectCatalog is null) await RefreshProjectsAsync();
        if (closing || projectCatalog?.Projects.FirstOrDefault(item => item.Id == project) is not { } named) return;
        try
        {
            var folder = await CliDialogs.PickFolderAsync($"Choose the folder of project {named.Name}");
            if (folder is null || closing) return;
            await ChangeProjectFolderAsync(project, folder);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            if (!closing) Notify("The folder picker is unavailable.", NoticeSeverity.Warning);
        }
    }

    /// <summary>A null folder clears it.</summary>
    internal async Task ChangeProjectFolderAsync(Guid project, string? folder)
    {
        var previous = projectFolders.GetValueOrDefault(project);
        try
        {
            using var saving = statusBar.Activity.Begin("Saving project folder…");
            var updated = await Task.Run(() =>
            {
                ProjectFolders.Save(project, folder);
                return ProjectFolders.Load();
            });
            foreach (var window in PreferenceWindows().Append(this).Distinct())
                window.projectFolders = updated;
            // Clearing asks nothing, so the notice offers the way back.
            if (!closing) Notify(folder is null ? "Project folder cleared." : "Project folder saved.", NoticeSeverity.Success,
                folder is null && previous is not null
                    ? new NoticeAction("Undo", () => RestoreProjectFolderAsync(project, previous)) : null);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            if (!closing) Notify(failure is InvalidDataException
                ? failure.Message : $"Could not save the project folder. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    // A folder that was set since then is newer than the undo, and stays.
    private async Task RestoreProjectFolderAsync(Guid project, string folder)
    {
        if (closing) return;
        await RefreshProjectsAsync();
        if (closing) return;
        if (projectFolders.ContainsKey(project))
            Notify("The project has a folder again, so nothing was changed.", NoticeSeverity.Information);
        else await ChangeProjectFolderAsync(project, folder);
    }
}
