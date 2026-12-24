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
        try
        {
            var updated = await Task.Run(() =>
            {
                ProjectFolders.Save(project, folder);
                return ProjectFolders.Load();
            });
            foreach (var window in PreferenceWindows().Append(this).Distinct())
                window.projectFolders = updated;
            if (!closing) Notify(folder is null ? "Project folder cleared." : "Project folder saved.", NoticeSeverity.Success);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            if (!closing) Notify(failure is InvalidDataException
                ? failure.Message : $"Could not save the project folder. {failure.Message}", NoticeSeverity.Failure);
        }
    }
}
