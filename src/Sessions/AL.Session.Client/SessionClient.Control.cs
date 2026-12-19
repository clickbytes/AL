using AL.Session.Contracts;
using global::Modules;

namespace AL.Session.Client;

// Statically bound clients reuse the authenticated control lane and its v1 error and sequence checks.
public sealed partial class SessionClient :
    IClient<ListSessions, SessionInfo[]>,
    IClient<AttachSession, SessionInfo>,
    IClient<TakeSession, SessionInfo>,
    IClient<ClaimSession, SessionInfo>,
    IClient<DetachSession, SessionAcknowledgement>,
    IClient<CloseSession, SessionAcknowledgement>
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
}
