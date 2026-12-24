using AL.Agents;

namespace AL.Desktop;

/// <summary>
/// The folders that the user chose for an agent: the folder of this AL session's project and the folders of the
/// recorded runs. Only the exact folder counts, because a folder below it can have settings of its own.
/// </summary>
internal static class ChosenAgentFolders
{
    internal static async Task<bool> ContainsAsync(Guid workspace, string folder) =>
        Same(await ProjectFolders.ProposedForAsync(workspace), folder) || await Task.Run(() =>
        {
            try { return AgentRunStore.OpenDefault().List().Any(run => Same(run.Folder, folder)); }
            // Without the history the user chooses the folder.
            catch (Exception failure) when (AgentHistorySource.Expected(failure)) { return false; }
        });

    private static bool Same(string? chosen, string folder) => chosen is not null && string.Equals(
        Path.TrimEndingDirectorySeparator(chosen), Path.TrimEndingDirectorySeparator(folder),
        StringComparison.OrdinalIgnoreCase);
}
