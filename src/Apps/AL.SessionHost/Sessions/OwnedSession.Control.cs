using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class OwnedSession
{
    // The authenticated caller is scoped to this dispatch. Mutations share the gate used by
    // input, extension effects, disconnect and reaping, including awaited lease retirement.
    internal sealed partial class ControlHandler(OwnedSession owner, Guid client) :
        IHandler<AttachSession, SessionInfo>,
        IHandler<TakeSession, SessionInfo>,
        IHandler<ClaimSession, SessionInfo>,
        IHandler<DetachSession, SessionAcknowledgement>,
        IHandler<CloseSession, SessionAcknowledgement>
    {
        public Task<SessionInfo> HandleAsync(AttachSession request, CancellationToken ct) =>
            UnderGateAsync(request.SessionId, ct, () =>
            {
                if (owner.members.Add(client)) owner.Record(stamp => new SessionAttached(stamp));
                return Task.FromResult(owner.Describe(client));
            }, attaching: true);

        public Task<SessionInfo> HandleAsync(TakeSession request, CancellationToken ct) =>
            AcquireAsync(request.SessionId, request.Epoch, onlyIfFree: false, ct);

        public Task<SessionInfo> HandleAsync(ClaimSession request, CancellationToken ct) =>
            AcquireAsync(request.SessionId, request.Epoch, onlyIfFree: true, ct);

        private Task<SessionInfo> AcquireAsync(Guid id, long epoch, bool onlyIfFree, CancellationToken ct) =>
            UnderGateAsync(id, ct, async () =>
            {
                if (owner.Exited) throw new ModuleError(SessionErrorCodes.SessionExited);
                var acquisition = owner.lease.Acquire(client, epoch, onlyIfFree);
                if (acquisition == WriterLease.Acquisition.Stale) throw new ModuleError(SessionErrorCodes.StaleEpoch);
                if (acquisition == WriterLease.Acquisition.Granted)
                {
                    owner.Record(stamp => new WriterChanged(stamp, true));
                    owner.SignalMembershipChange();
                    await owner.RetireWriterAsync();
                }
                return owner.Describe(client);
            });

        public Task<SessionAcknowledgement> HandleAsync(DetachSession request, CancellationToken ct) =>
            UnderGateAsync<SessionAcknowledgement>(request.SessionId, ct, async () =>
            {
                await owner.LeaveAsync(client);
                return default;
            });

        public Task<SessionAcknowledgement> HandleAsync(CloseSession request, CancellationToken ct) =>
            UnderGateAsync<SessionAcknowledgement>(request.SessionId, ct, async () =>
            {
                if (owner.Exited) throw new ModuleError(SessionErrorCodes.SessionExited);
                if (owner.lease.Current.Check(client, request.Epoch) is { } error) throw new ModuleError(error);
                await owner.EndUnderGateAsync();
                return default;
            });

        private async Task<T> UnderGateAsync<T>(Guid id, CancellationToken ct, Func<Task<T>> apply, bool attaching = false)
        {
            if (owner.Id != id) throw new ModuleError(SessionErrorCodes.SessionMissing);
            await owner.gate.WaitAsync(ct);
            try
            {
                if (owner.closed) throw new ModuleError(SessionErrorCodes.SessionClosed);
                if (!attaching && !owner.members.Contains(client)) throw new ModuleError(SessionErrorCodes.NotAttached);
                return await apply();
            }
            finally { owner.gate.Release(); }
        }
    }
}
