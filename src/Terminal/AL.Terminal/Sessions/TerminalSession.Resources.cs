using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession
{
    public bool TrySetLimits(TerminalJobLimits limits)
    {
        lock (lifecycle)
            return stopPrograms is null && disposal is null && process.TrySetLimits(limits);
    }

    public TerminalResourceSnapshot ReadResources()
    {
        lock (lifecycle)
            return process.ReadResources(available: stopPrograms is null && disposal is null);
    }
}
