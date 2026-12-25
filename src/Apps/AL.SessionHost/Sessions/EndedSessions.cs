using AL.Session.Contracts;

namespace AL.SessionHost;

/// <summary>How the last terminals that left the host came to their end, for a window that notices later.</summary>
internal sealed class EndedSessions
{
    private const int Kept = 32;
    private readonly Lock gate = new();
    private readonly Queue<SessionEnd> ends = new();

    internal void Remember(SessionEnd end)
    {
        lock (gate)
        {
            ends.Enqueue(end);
            while (ends.Count > Kept) ends.Dequeue();
        }
    }

    internal SessionEnd? Find(Guid session)
    {
        lock (gate) return ends.FirstOrDefault(end => end.Session == session);
    }
}
