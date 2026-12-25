using AL.Workspaces;

namespace AL.Desktop;

/// <summary>
/// Reads the saved sessions, their screens and which of their terminals still run. The open sessions are passed in,
/// because only their windows know what they show now. Every method reads storage, so call it away from the window.
/// </summary>
internal sealed class SessionSummaryReader(
    Func<IReadOnlyList<WorkspaceCatalogEntry>> entries,
    Func<Guid, WorkspaceSnapshot?> latest,
    Func<WorkspacePaneSnapshot, string?>? folder = null)
{
    private static readonly IReadOnlyDictionary<Guid, OpenSession> None = new Dictionary<Guid, OpenSession>();

    internal static SessionSummaryReader Stored() => new(
        () => SavedSessionNames.Remember(WorkspaceStorage.Catalog().List()),
        id => WorkspaceStorage.Open().Latest(id),
        StoredFolder);

    /// <summary>The last used comes first, and sessions without a saved layout come last, by name.</summary>
    internal IReadOnlyList<SessionSummary> Read(SessionHostInventory? host,
        IReadOnlyDictionary<Guid, OpenSession>? open = null)
    {
        open ??= None;
        var saved = entries().ToDictionary(entry => entry.WorkspaceId, SessionSummary.DisplayName);
        // A session that shows screens is listed before its first save.
        foreach (var (id, session) in open)
            if (session.Tabs is { Count: > 0 }) saved.TryAdd(id, session.Name ?? $"Session {id.ToString("N")[..8]}");
        var live = Live(host);
        return saved
            .Select(entry => Detail(entry.Key, entry.Value, host, live, open).Summary)
            .OrderByDescending(session => session.LastUsed)
            .ThenBy(session => session.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal SessionDetail ReadDetail(Guid id, string name, SessionHostInventory? host,
        IReadOnlyDictionary<Guid, OpenSession>? open = null)
    {
        var detail = Detail(id, name, host, Live(host), open ?? None);
        if (folder is null) return detail;
        return detail with
        {
            Screens = detail.Screens.Select(screen => screen with
            {
                Panes = screen.Panes.Select(pane => pane with { Folder = folder(pane.Saved) }).ToArray()
            }).ToArray()
        };
    }

    /// <summary>Where the saved layouts of the other sessions have the terminals of this host.</summary>
    internal IReadOnlyDictionary<Guid, TerminalPlace> Places(Guid generation, IReadOnlySet<Guid> open)
    {
        var places = new Dictionary<Guid, TerminalPlace>();
        foreach (var entry in entries().Where(entry => !open.Contains(entry.WorkspaceId)))
        {
            var number = 0;
            foreach (var tab in Tabs(entry.WorkspaceId, None, latest(entry.WorkspaceId)))
            {
                number++;
                foreach (var pane in tab.Root.EnumeratePanes())
                    if (pane.Session is { } link && link.OwnerGeneration == generation)
                        places.TryAdd(link.SessionId, new(SessionSummary.DisplayName(entry), number, pane.DisplayName));
            }
        }
        return places;
    }

    private SessionDetail Detail(Guid id, string name, SessionHostInventory? host, HashSet<Guid> live,
        IReadOnlyDictionary<Guid, OpenSession> open)
    {
        var snapshot = latest(id);
        var session = open.GetValueOrDefault(id);
        var screens = Tabs(id, open, snapshot).Select(tab => new SessionScreen(tab.DisplayName, tab.MarkerId,
            tab.Root.EnumeratePanes()
                .Select(pane => new SessionPane(pane, null, State(pane, session, host, live))).ToArray())).ToArray();
        var running = screens.SelectMany(screen => screen.Panes)
            .Where(pane => pane.State is SessionPaneState.Running or SessionPaneState.InBackground)
            .Select(pane => pane.Link).Distinct().Count();
        return new(new SessionSummary(id, name, screens.Length, host is null ? null : running, snapshot?.Info.CreatedUtc),
            session is not null, session?.Tabs is { Count: > 0 }, screens);
    }

    private static IReadOnlyList<WorkspaceTabSnapshot> Tabs(Guid id, IReadOnlyDictionary<Guid, OpenSession> open,
        WorkspaceSnapshot? snapshot) =>
        open.GetValueOrDefault(id)?.Tabs ?? snapshot?.Windows.SelectMany(window => window.Tabs).ToArray() ?? [];

    private static HashSet<Guid> Live(SessionHostInventory? host) =>
        host?.Sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet() ?? [];

    private static SessionPaneState State(WorkspacePaneSnapshot pane, OpenSession? open, SessionHostInventory? host,
        HashSet<Guid> live)
    {
        if (open?.EndedPanes.Contains(pane.Id) == true) return SessionPaneState.Ended;
        if (pane.Session is not { } link) return SessionPaneState.Empty;
        if (host is null) return SessionPaneState.Unknown;
        if (link.OwnerGeneration != host.Generation || !live.Contains(link.SessionId)) return SessionPaneState.Ended;
        return open?.Tabs is null ? SessionPaneState.InBackground : SessionPaneState.Running;
    }

    private static string? StoredFolder(WorkspacePaneSnapshot pane)
    {
        var configured = pane.WorkingDirectoryId ?? "";
        try { configured = TerminalFolders.Resolve(WorkspaceStorage.Folders(), pane.Session, configured); }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e)) { }
        return configured.Length == 0 ? null : configured;
    }
}
