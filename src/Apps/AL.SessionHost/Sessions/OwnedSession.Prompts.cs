using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class OwnedSession
{
    private TerminalPrompts ReadPrompts() => pty.ReadPrompts();

    internal sealed partial class ControlHandler : IHandler<ReadSessionPrompts, TerminalPrompts>
    {
        public Task<TerminalPrompts> HandleAsync(ReadSessionPrompts request, CancellationToken ct) =>
            UnderGateAsync(request.SessionId, ct, () => Task.FromResult(owner.ReadPrompts()));
    }
}
