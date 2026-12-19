using System.IO.Pipes;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

// A lane owns its pending accept and its own fixed budget of live connections.
// The broker drives both lanes from one loop so shutdown covers both atomically.
[SupportedOSPlatform("windows")]
internal sealed class PipeListener(string name, int capacity) : IAsyncDisposable
{
    private readonly ConnectionBudget clients = new(capacity);
    private readonly CancellationTokenSource stop = new();
    private NamedPipeServerStream? pending;
    private Task? accept;

    internal bool IsIdle => clients.IsIdle && accept?.IsCompleted != true;

    internal async Task PollAsync(List<Task> changes, Func<NamedPipeServerStream,Task> service)
    {
        await clients.CollectAsync();
        if (accept?.IsCompleted == true)
        {
            await accept;
            clients.Track(service(pending!));
            pending = null;
            accept = null;
        }
        if (clients.Available && pending == null)
        {
            pending = new NamedPipeServerStream(name, PipeDirection.InOut, capacity,
                PipeTransmissionMode.Byte, Endpoint.Options, Wire.Limit + 4, Wire.Limit + 4);
            accept = pending.WaitForConnectionAsync(stop.Token);
        }
        if (accept != null) changes.Add(accept);
        clients.Watch(changes);
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try
        {
            if (accept != null) await accept;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            pending?.Dispose();
            stop.Dispose();
            await clients.DrainAsync();
        }
    }
}
