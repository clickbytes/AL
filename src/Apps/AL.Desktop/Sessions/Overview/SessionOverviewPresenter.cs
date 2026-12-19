using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class SessionOverviewPresenter
{
    private IReadOnlyList<SessionInfo> overviewSessions = [];
    private SessionInfo? endedOverviewSelection;
    internal Guid Generation { get; private set; }

    internal IReadOnlyList<SessionOverviewRow> Rows(IReadOnlyList<SessionInfo> sessions, Guid generation,
        bool connected, Guid? selectedId, Func<Guid, SessionInfo?> attachment)
    {
        if (generation != Guid.Empty)
        {
            if (generation == Generation && selectedId is { } selected && !sessions.Any(session => session.Id == selected))
                endedOverviewSelection = overviewSessions.FirstOrDefault(session => session.Id == selected) ?? endedOverviewSelection;
            else
                endedOverviewSelection = null;
            overviewSessions = sessions;
            Generation = generation;
        }
        var visibleSessions = generation == Guid.Empty ? overviewSessions : sessions;
        var rows = visibleSessions.Select(session =>
        {
            var attached = attachment(session.Id);
            var state = ResourceInspector.DescribeSession(session, attached, connected);
            return new SessionOverviewRow(session.Id, WorkspaceStyle.ProfileLabel(session.Shell), session.ProcessId,
                state, !session.Exited, session.Exited ? "Ended" : attached switch
                {
                    { CanWrite: true } => "Writer",
                    not null => "Observer",
                    _ => "Detached"
                });
        }).ToList();
        if (endedOverviewSelection is { } ended && selectedId == ended.Id && !rows.Any(row => row.Id == ended.Id))
            rows.Add(new SessionOverviewRow(ended.Id, WorkspaceStyle.ProfileLabel(ended.Shell), ended.ProcessId, "Session ended", false));
        return rows;
    }
}
