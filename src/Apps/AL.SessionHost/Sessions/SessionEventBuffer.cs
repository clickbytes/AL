using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed record SessionEventState(SessionStamp Stamp, int Members, bool Writer, TerminalJobLimits? Limits);
internal sealed record SessionEventSnapshot(Guid Generation, long Position, SessionEventState[] Sessions);
internal readonly record struct SessionChange(long Position, SessionEvent Event);

// This index is updated synchronously with a successful mutation. It has no client-specific
// visibility rules. A slow projection can replace its entire state at one consistent position.
internal sealed class SessionEventBuffer
{
    private readonly Lock sync = new();
    private readonly Dictionary<Guid, (OwnedSession Owner, SessionEventState State)> entries = [];
    private readonly List<SessionEventDispatcher> subscribers = [];
    private long position;
    internal Guid Generation { get; } = Guid.NewGuid();

    internal void Subscribe(SessionEventDispatcher subscriber)
    {
        lock (sync)
        {
            if (subscribers.Contains(subscriber)) throw new InvalidOperationException("Duplicate session subscriber.");
            subscribers.Add(subscriber);
            subscriber.Initialize(Snapshot());
        }
    }

    internal void Unsubscribe(SessionEventDispatcher subscriber)
    {
        lock (sync) subscribers.Remove(subscriber);
    }

    internal SessionEventSnapshot Snapshot()
    {
        lock (sync) return new(Generation, position, entries.Values.Select(x => x.State).ToArray());
    }

    internal bool Publish(OwnedSession owner, Func<bool> insert)
    {
        lock (sync)
        {
            // A reaper can remove the directory entry before disposal finishes.
            // Keep the ID reserved until its terminal event has been recorded.
            if (entries.ContainsKey(owner.Id) || !insert()) return false;
            var stamp = new SessionStamp(Generation, owner.Id, 1, 1);
            entries[owner.Id] = (owner, new(stamp, 1, true, null));
            Notify(new SessionCreated(stamp));
            return true;
        }
    }

    internal void Record(OwnedSession owner, long epoch, int members, bool writer, Func<SessionStamp, SessionEvent> create)
    {
        lock (sync)
        {
            if (!entries.TryGetValue(owner.Id, out var current) || current.Owner != owner) return;
            var stamp = current.State.Stamp with { Sequence = current.State.Stamp.Sequence + 1, Epoch = epoch };
            var change = create(stamp);
            if (change is SessionEnded) entries.Remove(owner.Id);
            else entries[owner.Id] = (owner, new(stamp, members, writer,
                change is LimitsChanged changed ? changed.Limits : current.State.Limits));
            Notify(change);
        }
    }

    private void Notify(SessionEvent change)
    {
        var item = new SessionChange(++position, change);
        // Only a bounded, non-blocking enqueue. Never invoke subscriber code on the writer.
        foreach (var subscriber in subscribers) subscriber.Offer(item);
    }
}
