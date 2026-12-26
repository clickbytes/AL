using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class OwnedSession
{
    private bool? IsIdle => pty.IsIdle;

    internal sealed partial class ControlHandler :
        IHandler<ReadSessionIdle, SessionIdle>,
        IHandler<EndIdleSession, SessionAcknowledgement>
    {
        // Needs no membership: it reads nothing of the screen, and the caller may be about to leave.
        public Task<SessionIdle> HandleAsync(ReadSessionIdle request, CancellationToken ct) =>
            UnderGateAsync(request.SessionId, ct, () => Task.FromResult(new SessionIdle(owner.IsIdle)),
                attaching: true);

        public Task<SessionAcknowledgement> HandleAsync(EndIdleSession request, CancellationToken ct) =>
            UnderGateAsync<SessionAcknowledgement>(request.SessionId, ct, async () =>
            {
                owner.RequireWriter(client, request.Epoch);
                // Under the gate that input takes: a line that was written before this request has already marked the
                // terminal as not idle, and no other can be written until it has ended.
                if (owner.IsIdle != true) throw new ModuleError(SessionErrorCodes.SessionBusy);
                await owner.StopUnderGateAsync();
                return default;
            });
    }
}
