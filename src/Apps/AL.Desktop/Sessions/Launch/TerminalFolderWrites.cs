using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Writes one snapshot at a time and remembers only folders that reached storage.</summary>
internal sealed class TerminalFolderWrites(Func<WorkspaceSessionLink, string, bool> save)
{
    private readonly Dictionary<WorkspaceSessionLink, string> last = [];
    private Task pending = Task.CompletedTask;

    internal bool Idle => pending.IsCompleted;

    internal Task QueueAsync(IReadOnlyDictionary<WorkspaceSessionLink, string> candidates)
    {
        var prior = pending;
        if (candidates.Count == 0) return prior;
        return pending = Task.Run(async () =>
        {
            await prior;
            foreach (var (link, folder) in candidates)
            {
                if (last.GetValueOrDefault(link) == folder) continue;
                try
                {
                    if (save(link, folder)) last[link] = folder;
                }
                catch (Exception e) when (TerminalArchiveMaintenance.Expected(e)) { /* Retry at next sample. */ }
            }
        });
    }
}
