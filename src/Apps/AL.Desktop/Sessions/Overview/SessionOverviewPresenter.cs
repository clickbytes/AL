using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What the window knows about a terminal besides what the host lists.</summary>
internal sealed record TerminalFacts(TerminalPlace? Place = null, string? Folder = null);

internal sealed class SessionOverviewPresenter(AgentAccounts accounts, AgentStates states)
{
    private IReadOnlyList<SessionInfo> overviewSessions = [];
    internal Guid Generation { get; private set; }

    internal IReadOnlyList<SessionOverviewRow> Rows(IReadOnlyList<SessionInfo> sessions, Guid generation,
        bool connected, Guid? activeWriter, Func<Guid, SessionInfo?> attachment, Func<Guid, TerminalFacts> facts)
    {
        if (generation != Guid.Empty)
        {
            overviewSessions = sessions;
            Generation = generation;
        }
        var visibleSessions = generation == Guid.Empty ? overviewSessions : sessions;
        var now = DateTimeOffset.UtcNow;
        var rows = visibleSessions.Select(session =>
        {
            var attached = attachment(session.Id);
            var known = facts(session.Id);
            var model = TerminalRowPresenter.Build(session, accounts.LabelFor(session.Id), known.Place,
                known.Folder, attached is { CanWrite: false }, now);
            return new SessionOverviewRow(new OverviewTarget(Generation, session), model,
                connected && !session.Exited,
                connected && !session.Exited && (attached is null || activeWriter == session.Id),
                session.Exited ? null : states.Find(session.Id));
        }).ToList();
        return rows;
    }
}
