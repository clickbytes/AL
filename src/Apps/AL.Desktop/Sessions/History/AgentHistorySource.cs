using System.Data.Common;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Reads the stored history and what the computer says about it. Call it off the UI thread.</summary>
internal static class AgentHistorySource
{
    /// <summary>The runs that have a session now. See <see cref="LinksThenSessionsAsync"/>.</summary>
    internal static IReadOnlySet<Guid> LinkedRuns()
    {
        try { return WorkspaceStorage.RunWorkspaces().Load().Keys.ToHashSet(); }
        catch (Exception failure) when (Expected(failure)) { return new HashSet<Guid>(); }
    }

    /// <summary>
    /// Reads the links and then the sessions of the host, in this order: the session of every run that is linked by
    /// then exists, so the host lists it. A run that is linked later is not among the links.
    /// </summary>
    /// <returns>No links when the sessions are not known, so that nothing is removed on the word of an older list.</returns>
    internal static async Task<(IReadOnlySet<Guid> Linked, TSessions? Sessions)> LinksThenSessionsAsync<TSessions>(
        Func<IReadOnlySet<Guid>> links, Func<Task<TSessions?>> sessions) where TSessions : class
    {
        var linked = await Task.Run(links);
        var read = await sessions();
        return (read is null ? new HashSet<Guid>() : linked, read);
    }

    /// <summary>The links that can go: those of runs that are neither recorded nor running.</summary>
    /// <param name="linked">The runs that had a link before <paramref name="live"/> was read. A run that started later
    /// may be neither listed nor recorded yet, so its link is never among these.</param>
    internal static IReadOnlySet<Guid> Unlinked(IReadOnlySet<Guid> linked, IEnumerable<Guid> recorded, IReadOnlySet<Guid> live)
    {
        var known = recorded.ToHashSet();
        return linked.Where(run => !known.Contains(run) && !live.Contains(run)).ToHashSet();
    }

    /// <param name="live">The sessions of the connected host that have not exited.</param>
    /// <param name="linked">The links of <see cref="LinksThenSessionsAsync"/>.</param>
    internal static AgentHistoryData Load(IReadOnlySet<Guid> live, IReadOnlySet<Guid> linked)
    {
        var runs = AgentRunStore.OpenDefault().List();
        var warnings = new List<string>();
        var profiles = Part<IReadOnlyList<AgentProfile>>(() => AgentProfileStore.OpenDefault().List(), [],
            "The agent accounts could not be read.");
        var projects = Part(() => WorkspaceStorage.Projects().Load(),
            new WorkspaceProjectCatalog([], new Dictionary<Guid, Guid>()), "The projects could not be read.");
        var folders = Part(ProjectFolders.Load, new Dictionary<Guid, string>(), "The project folders could not be read.");
        var workspaces = Part(() =>
        {
            var store = WorkspaceStorage.RunWorkspaces();
            store.Remove(Unlinked(linked, runs.Select(run => run.Id), live));
            return store.Load();
        }, new Dictionary<Guid, Guid>(), "The sessions of the runs could not be read.");
        var elsewhere = runs.Where(run => run.Ended is null && !live.Contains(run.Id) && AgentRunProcess.IsRunning(run))
            .Select(run => run.Id).ToHashSet();
        var missing = runs.Select(run => run.Folder).Concat(folders.Values).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(folder => !RecoveryFolder.IsAvailable(folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(runs, profiles, projects, workspaces, folders, live, elsewhere, missing, string.Join(' ', warnings));

        T Part<T>(Func<T> read, T fallback, string warning)
        {
            try { return read(); }
            catch (Exception failure) when (Expected(failure))
            {
                warnings.Add(warning);
                return fallback;
            }
        }
    }

    internal static bool Expected(Exception failure) => failure is IOException or UnauthorizedAccessException
        or InvalidDataException or InvalidOperationException or NotSupportedException or ArgumentException
        or CryptographicException or DbException or COMException;
}
