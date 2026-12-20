using AL.Session.Contracts;
namespace AL.SessionHost;

// OwnedSession serializes mutations with its gate. Readers see a coherent pair.
internal sealed class WriterLease(Guid creator)
{
    internal enum Acquisition { Stale, Occupied, Granted }

    internal sealed record Snapshot(Guid Writer, long Epoch)
    {
        internal string? Check(Guid client, long epoch) =>
            epoch != Epoch ? SessionErrorCodes.StaleEpoch : Writer != client ? SessionErrorCodes.Observer : null;
    }

    private volatile Snapshot current = new(creator, 1);
    internal Snapshot Current => current;

    internal bool Release(Guid client)
    {
        if (current.Writer != client) return false;
        Transfer(Guid.Empty);
        return true;
    }

    internal Acquisition Acquire(Guid client, long epoch, bool onlyIfFree)
    {
        if (epoch != current.Epoch) return Acquisition.Stale;
        if (onlyIfFree && current.Writer != Guid.Empty) return Acquisition.Occupied;
        Transfer(client);
        return Acquisition.Granted;
    }

    private void Transfer(Guid client) => current = new(client, checked(current.Epoch + 1));
}
