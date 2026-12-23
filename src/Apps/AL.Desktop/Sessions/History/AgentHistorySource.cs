using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Reads the stored history and what the computer says about it. Call it off the UI thread.</summary>
internal static class AgentHistorySource
{
    /// <param name="live">The sessions of the connected host that have not exited.</param>
    internal static AgentHistoryData Load(IReadOnlySet<Guid> live)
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
            // A run that has just started may not be saved yet.
            store.Retain(runs.Select(run => run.Id).Concat(live).ToHashSet());
            return store.Load();
        }, new Dictionary<Guid, Guid>(), "The sessions of the runs could not be read.");
        var elsewhere = runs.Where(run => run.Ended is null && !live.Contains(run.Id) && IsRunning(run))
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

    /// <summary>A process ID is reused, so the start time has to match as well.</summary>
    internal static bool IsRunning(AgentRun run)
    {
        try
        {
            using var process = Process.GetProcessById(run.ProcessId);
            return process.StartTime.ToUniversalTime().Ticks == run.ProcessStartedUtcTicks;
        }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or Win32Exception
            or NotSupportedException)
        {
            return false;
        }
    }
}
