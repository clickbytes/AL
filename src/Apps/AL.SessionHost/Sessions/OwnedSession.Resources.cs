using AL.Runtime.Resources;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class OwnedSession
{
    private TerminalResourceSnapshot ReadResources() => pty.ReadResources();

    private void RequireWriter(Guid client, long epoch)
    {
        if (Exited) throw new ModuleError(SessionErrorCodes.SessionExited);
        if (lease.Current.Check(client, epoch) is { } error) throw new ModuleError(error);
    }

    private TerminalResourceSnapshot ApplyCpuLimit(int basisPoints)
    {
        if (basisPoints is < 1 or > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)
            throw new ModuleError(SessionErrorCodes.InvalidCpuLimit);
        var previous = ReadResources().RequestedCpuBasisPoints.Value;
        bool Apply() => pty.TrySetCpuLimit(basisPoints);
        var result = cpuReservation?.Invoke(basisPoints, Apply)
            ?? (Apply() ? AdmissionResult.Accepted : AdmissionResult.ApplyRejected);
        if (result != AdmissionResult.Accepted)
            throw new ModuleError(result == AdmissionResult.ApplyRejected
                ? SessionErrorCodes.CpuLimitUnavailable : SessionErrorCodes.CpuCapacityUnavailable);
        if (previous != basisPoints) Record(stamp => new CpuLimitChanged(stamp, basisPoints));
        return ReadResources();
    }

    internal sealed partial class ControlHandler :
        IHandler<ReadSessionResources, TerminalResourceSnapshot>,
        IHandler<SetSessionCpuLimit, TerminalResourceSnapshot>
    {
        public Task<TerminalResourceSnapshot> HandleAsync(ReadSessionResources request, CancellationToken ct) =>
            UnderGateAsync(request.SessionId, ct, () => Task.FromResult(owner.ReadResources()));

        public Task<TerminalResourceSnapshot> HandleAsync(SetSessionCpuLimit request, CancellationToken ct) =>
            AsWriterAsync(request.SessionId, request.Epoch, ct, () => owner.ApplyCpuLimit(request.BasisPoints));

        internal Task<T> AsWriterAsync<T>(Guid id, long epoch, CancellationToken ct, Func<T> apply) =>
            UnderGateAsync(id, ct, () =>
            {
                ct.ThrowIfCancellationRequested();
                owner.RequireWriter(client, epoch);
                return Task.FromResult(apply());
            });
    }
}
