using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Reads the saved sessions and counts which of their terminals still run.</summary>
internal sealed class SessionSummaryReader(
    Func<IReadOnlyList<WorkspaceCatalogEntry>> entries,
    Func<Guid, WorkspaceSnapshot?> latest)
{
    internal static SessionSummaryReader Stored() => new(
        () => SavedSessionNames.Remember(WorkspaceStorage.Catalog().List()),
        id => WorkspaceStorage.Open().Latest(id));

    /// <summary>
    /// The last used comes first, and sessions without a saved layout come last, by name.
    /// Without a host no terminal counts as running. Reads storage, so call it away from the window.
    /// </summary>
    internal IReadOnlyList<SessionSummary> Read(SessionHostInventory? host)
    {
        var live = host?.Sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet() ?? [];
        return entries()
            .Select(entry => Summarize(entry, latest(entry.WorkspaceId), host?.Generation, live))
            .OrderByDescending(session => session.LastUsed)
            .ThenBy(session => session.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static SessionSummary Summarize(WorkspaceCatalogEntry entry, WorkspaceSnapshot? snapshot,
        Guid? generation, HashSet<Guid> live)
    {
        var screens = snapshot?.Windows.SelectMany(window => window.Tabs).ToArray() ?? [];
        var running = screens.SelectMany(screen => screen.Root.EnumeratePanes())
            .Select(pane => pane.Session).OfType<WorkspaceSessionLink>().Distinct()
            .Count(link => link.OwnerGeneration == generation && live.Contains(link.SessionId));
        return new(entry.WorkspaceId, SessionSummary.DisplayName(entry), screens.Length, running, snapshot?.Info.CreatedUtc);
    }
}
