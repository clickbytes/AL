using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.SessionHost;

internal sealed class ListSessionsHandler(IEnumerable<OwnedSession> sessions, Guid client) :
    IHandler<ListSessions, SessionInfo[]>
{
    public Task<SessionInfo[]> HandleAsync(ListSessions request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(sessions.Select(session => session.Describe(client))
            .Where(s => !s.Exited).OrderBy(s => s.StartedUtcTicks).ToArray());
    }
}

// Only validated v1 control operations cross this adapter. A null task means that
// the request belongs to a different path (e.g. data streaming or PTY input).
internal static class SessionControlRoute
{
    internal static Task<Reply> ListAsync(Guid client, IEnumerable<OwnedSession> sessions, Reply reply, CancellationToken ct) =>
        Send<ListSessions, SessionInfo[]>(new ListSessionsHandler(sessions, client), new(), reply,
            static (envelope, entries) => envelope with { Sessions = entries }, ct);

    internal static Task<Reply>? Dispatch(Request request, Reply reply, OwnedSession session, CancellationToken ct) =>
        request.Op switch
        {
            "attach" => Send<AttachSession, SessionInfo>(new OwnedSession.ControlHandler(session, request.Client),
                new(request.Session), reply, Describe, ct),
            "take" => Send<TakeSession, SessionInfo>(new OwnedSession.ControlHandler(session, request.Client),
                new(request.Session, request.Epoch), reply, Describe, ct),
            "claim" => Send<ClaimSession, SessionInfo>(new OwnedSession.ControlHandler(session, request.Client),
                new(request.Session, request.Epoch), reply, Describe, ct),
            "detach" => Send<DetachSession, SessionAcknowledgement>(new OwnedSession.ControlHandler(session, request.Client),
                new(request.Session), reply, Acknowledge, ct),
            "close" => Send<CloseSession, SessionAcknowledgement>(new OwnedSession.ControlHandler(session, request.Client),
                new(request.Session, request.Epoch), reply, Acknowledge, ct),
            _ => null
        };

    private static Reply Describe(Reply reply, SessionInfo info) => reply with { Info = info };
    private static Reply Acknowledge(Reply reply, SessionAcknowledgement _) => reply;

    private static async Task<Reply> Send<Q, T>(IHandler<Q, T> handler, Q request, Reply reply,
        Func<Reply, T, Reply> encode, CancellationToken ct) where Q : IRequest<T>
    {
        try { return encode(reply, await handler.HandleAsync(request, ct)); }
        catch (ModuleError error) { return reply with { Error = error.Message }; }
    }
}
