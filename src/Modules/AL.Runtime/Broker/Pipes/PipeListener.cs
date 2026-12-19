using System.IO.Pipes;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

// A lane shares its fixed budget between pending accepts and live connections.
// The broker drives both lanes from one loop so shutdown covers both atomically.
[SupportedOSPlatform("windows")]
internal sealed class PipeListener(string name, int capacity) : IAsyncDisposable
{
    private readonly ConnectionBudget clients = new(capacity);
    private readonly CancellationTokenSource stop = new();
    private readonly List<(NamedPipeServerStream Pipe, Task Accepted)> pending = new(capacity);

    internal bool IsIdle => clients.IsIdle && !pending.Exists(static slot => slot.Accepted.IsCompleted);

    internal async Task PollAsync(List<Task> changes, Func<NamedPipeServerStream,Task> service)
    {
        await clients.CollectAsync();
        for (int i = 0; i < pending.Count;)
        {
            var slot = pending[i];
            if (!slot.Accepted.IsCompleted)
            {
                i++;
                continue;
            }
            await slot.Accepted;
            clients.Track(service(slot.Pipe));
            pending.RemoveAt(i);
        }

        // Windows connects to an existing pipe instance. Post all free slots so
        // authenticating one peer does not consume the next peer's connect budget.
        while (pending.Count < clients.Free)
        {
            var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, capacity,
                PipeTransmissionMode.Byte, Endpoint.Options, Wire.Limit + 4, Wire.Limit + 4);
            try { pending.Add((pipe, pipe.WaitForConnectionAsync(stop.Token))); }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }
        foreach (var slot in pending) changes.Add(slot.Accepted);
        clients.Watch(changes);
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try
        {
            await Task.WhenAll(pending.Select(static slot => slot.Accepted));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            foreach (var slot in pending) slot.Pipe.Dispose();
            pending.Clear();
            stop.Dispose();
            await clients.DrainAsync();
        }
    }
}
