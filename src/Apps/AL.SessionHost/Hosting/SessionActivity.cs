using AL.Session.Contracts;

namespace AL.SessionHost;

// Local diagnostic view. It never grants access or controls the lifetime of a terminal.
internal sealed class SessionActivity : ISessionSubscriber
{
    private readonly Lock sync = new();
    private readonly Dictionary<Guid, SessionEventState> live = [];
    private Guid generation;

    internal SessionEventState[] Capture()
    {
        lock (sync) return live.Values.ToArray();
    }

    public Task ReplaceAsync(SessionEventSnapshot snapshot, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (sync)
        {
            generation = snapshot.Generation;
            live.Clear();
            foreach (var state in snapshot.Sessions) live.Add(state.Stamp.SessionId, state);
        }
        return Task.CompletedTask;
    }

    public Task OnAsync(SessionEvent message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (sync)
        {
            var stamp = message.Stamp;
            if (stamp.Generation != generation) return Task.CompletedTask;
            if (!live.TryGetValue(stamp.SessionId, out var previous))
            {
                if (message is SessionCreated && stamp.Sequence == 1)
                    live.Add(stamp.SessionId, new(stamp, 1, true, null));
                else if (message is not SessionEnded) throw new InvalidDataException("Missing session start.");
                return Task.CompletedTask;
            }
            if (stamp.Sequence <= previous.Stamp.Sequence) return Task.CompletedTask;
            if (stamp.Sequence != previous.Stamp.Sequence + 1) throw new InvalidDataException("Session event gap.");
            if (message is SessionEnded) live.Remove(stamp.SessionId);
            else
            {
                var next = previous with { Stamp = stamp };
                live[stamp.SessionId] = message switch
                {
                    SessionAttached => next with { Members = previous.Members + 1 },
                    SessionDetached => next with { Members = previous.Members - 1 },
                    WriterChanged writer => next with { Writer = writer.Occupied },
                    CpuLimitChanged cpu => next with { CpuLimit = cpu.BasisPoints },
                    _ => throw new InvalidDataException("Unexpected session event.")
                };
            }
        }
        return Task.CompletedTask;
    }
}
