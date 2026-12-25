using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class SessionOverviewPresenter
{
    private IReadOnlyList<SessionInfo> overviewSessions = [];
    internal Guid Generation { get; private set; }

    internal IReadOnlyList<SessionOverviewRow> Rows(IReadOnlyList<SessionInfo> sessions, Guid generation,
        bool connected, Guid? activeWriter, Func<Guid, SessionInfo?> attachment, Func<Guid, string> placement)
    {
        if (generation != Guid.Empty)
        {
            overviewSessions = sessions;
            Generation = generation;
        }
        var visibleSessions = generation == Guid.Empty ? overviewSessions : sessions;
        var rows = visibleSessions.Select(session =>
        {
            var attached = attachment(session.Id);
            var state = ResourceInspector.DescribeSession(session, attached, connected);
            return new SessionOverviewRow(new OverviewTarget(Generation, session),
                state, connected && !session.Exited, session.Exited ? "Ended" : attached switch
                {
                    { CanWrite: true } => "Writer",
                    not null => "Observer",
                    _ => placement(session.Id)
                }, connected && !session.Exited && (attached is null || activeWriter == session.Id),
                AgentAccounts.Shared.LabelFor(session.Id), session.Exited ? null : AgentStates.Shared.Find(session.Id));
        }).ToList();
        return rows;
    }
}
