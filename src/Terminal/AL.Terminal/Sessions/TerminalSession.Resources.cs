using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession
{
    public bool TrySetCpuLimit(int basisPoints)
    {
        lock (lifecycle)
            return stopPrograms is null && disposal is null && process.TrySetCpuLimit(basisPoints);
    }

    public TerminalResourceSnapshot ReadResources()
    {
        lock (lifecycle)
            return process.ReadResources(available: stopPrograms is null && disposal is null);
    }
}
