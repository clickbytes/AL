using AL.Session.Contracts;
using global::Modules;

namespace AL.Session.Client;

// Statically bound clients reuse the authenticated control lane and its error and sequence checks.
public sealed partial class SessionClient :
    IClient<ListSessions, SessionInfo[]>,
    IClient<AttachSession, SessionInfo>,
    IClient<TakeSession, SessionInfo>,
    IClient<ClaimSession, SessionInfo>,
    IClient<DetachSession, SessionAcknowledgement>,
    IClient<CloseSession, SessionAcknowledgement>,
    IClient<EndIdleSession, SessionAcknowledgement>,
    IClient<ReadSessionIdle, SessionIdle>
{
    public async Task<SessionInfo[]> SendAsync(ListSessions request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await control.CallAsync(New("list"), ct)).Sessions ?? throw new InvalidDataException("missing_list");
    }

    public async Task<SessionInfo> SendAsync(AttachSession request, CancellationToken ct) =>
        Info(await control.CallAsync(New("attach", request.SessionId), ct));

    public async Task<SessionInfo> SendAsync(TakeSession request, CancellationToken ct) =>
        Info(await control.CallAsync(New("take", request.SessionId, request.Epoch), ct));

    public async Task<SessionInfo> SendAsync(ClaimSession request, CancellationToken ct) =>
        Info(await control.CallAsync(New("claim", request.SessionId, request.Epoch), ct));

    public async Task<SessionAcknowledgement> SendAsync(DetachSession request, CancellationToken ct)
    {
        await control.CallAsync(New("detach", request.SessionId), ct);
        return default;
    }

    public async Task<SessionAcknowledgement> SendAsync(CloseSession request, CancellationToken ct)
    {
        await control.CallAsync(New("close", request.SessionId, request.Epoch), ct);
        return default;
    }

    public async Task<SessionAcknowledgement> SendAsync(EndIdleSession request, CancellationToken ct)
    {
        await control.CallAsync(New("close.idle", request.SessionId, request.Epoch), ct);
        return default;
    }

    public async Task<SessionIdle> SendAsync(ReadSessionIdle request, CancellationToken ct) =>
        (await control.CallAsync(New("terminal.idle", request.SessionId), ct)).Idle
            ?? throw new InvalidDataException("missing_session_idle");
}
