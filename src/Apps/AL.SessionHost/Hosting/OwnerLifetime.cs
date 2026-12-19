namespace AL.SessionHost;

// Serialize the final idle decision with admission, including connections shorter than a reap interval.
internal sealed class OwnerLifetime(SessionDirectory sessions, Func<long> milliseconds)
{
    private readonly object gate = new();
    private long idleSince = milliseconds();
    private int active;
    private bool stopping;

    internal bool TryEnter()
    {
        lock (gate)
        {
            if (stopping) return false;
            active++;
            return true;
        }
    }

    internal void Leave()
    {
        lock (gate)
        {
            if (--active == 0) idleSince = milliseconds();
        }
    }

    internal bool TryExpire()
    {
        lock (gate)
        {
            if (active > 0 || !sessions.Empty)
            {
                idleSince = milliseconds();
                return false;
            }
            if (milliseconds() - idleSince < 5000) return false;
            stopping = true;
            return true;
        }
    }
}
