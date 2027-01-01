using AL.Resources;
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

    private TerminalResourceSnapshot ApplyLimits(TerminalJobLimits limits)
    {
        if (!limits.IsValid()) throw new ModuleError(SessionErrorCodes.InvalidLimits);
        var previous = ReadResources().RequestedLimits;
        bool Apply() => pty.TrySetLimits(limits);
        var result = reservation?.Invoke(limits, Apply)
            ?? (Apply() ? AdmissionResult.Accepted : AdmissionResult.ApplyRejected);
        if (result != AdmissionResult.Accepted)
            throw new ModuleError(result == AdmissionResult.ApplyRejected
                ? SessionErrorCodes.LimitsUnavailable : SessionErrorCodes.CpuCapacityUnavailable);
        if (previous != limits) Record(stamp => new LimitsChanged(stamp, limits));
        return ReadResources();
    }

    internal sealed partial class ControlHandler :
        IHandler<ReadSessionResources, TerminalResourceSnapshot>,
        IHandler<SetSessionLimits, TerminalResourceSnapshot>
    {
        public Task<TerminalResourceSnapshot> HandleAsync(ReadSessionResources request, CancellationToken ct) =>
            UnderGateAsync(request.SessionId, ct, () => Task.FromResult(owner.ReadResources()));

        public Task<TerminalResourceSnapshot> HandleAsync(SetSessionLimits request, CancellationToken ct) =>
            AsWriterAsync(request.SessionId, request.Epoch, ct, () => owner.ApplyLimits(request.Limits));

        internal Task<T> AsWriterAsync<T>(Guid id, long epoch, CancellationToken ct, Func<T> apply) =>
            UnderGateAsync(id, ct, () =>
            {
                ct.ThrowIfCancellationRequested();
                owner.RequireWriter(client, epoch);
                return Task.FromResult(apply());
            });
    }
}
