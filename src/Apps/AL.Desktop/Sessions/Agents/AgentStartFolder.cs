using AL.Agents;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Where a start of an account goes without a question.</summary>
/// <param name="Folder">Null when the user has to choose.</param>
/// <param name="Suggested">The folder of the current terminal, at which the folder picker opens.</param>
internal readonly record struct AgentStartFolder(string? Folder, string? Suggested)
{
    /// <summary>
    /// The folder of the current terminal when the user chose it before, otherwise the folder of the newest run of
    /// the account.
    /// </summary>
    internal static async Task<AgentStartFolder> FindAsync(Guid profileId, Func<Task<string?>> current,
        Func<string, Task<bool>> choseBefore, Func<Guid, Task<string?>> lastRun, Func<bool> wanted)
    {
        var seen = await current();
        // Nothing follows a call after which the window no longer asks.
        if (!wanted()) return default;
        var chosen = seen is not null && await choseBefore(seen);
        if (!wanted()) return default;
        return new(chosen ? seen : await lastRun(profileId), seen);
    }

    /// <summary>The folder of the newest recorded run of the account that still exists.</summary>
    internal static Task<string?> OfLastRunAsync(Guid profileId) => Task.Run(() =>
    {
        try
        {
            return AgentRunStore.OpenDefault().List().Where(run => run.ProfileId == profileId)
                .OrderByDescending(run => run.Started).Select(run => run.Folder)
                .FirstOrDefault(folder => RecoveryFolder.IsAvailable(folder));
        }
        // Without the history the user chooses the folder.
        catch (Exception failure) when (AgentHistorySource.Expected(failure)) { return null; }
    });
}
