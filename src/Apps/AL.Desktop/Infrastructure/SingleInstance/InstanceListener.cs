using System.IO.Pipes;
using AL.Session.Transport;

namespace AL.Desktop;

/// <summary>
/// Opens a window for a later start. Only the same user reaches the pipe. It sends the process id, reads one request
/// and answers with one byte.
/// </summary>
internal sealed class InstanceListener : IDisposable
{
    internal const byte OpenWindow = 1;
    internal const byte Opened = 1;
    internal const byte Refused = 0;
    // A caller that says nothing is dropped.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource stop = new();
    private readonly string name;
    private readonly Func<CancellationToken, Task<bool>> open;

    /// <param name="open">
    /// Opens a window, or answers false because AL is ending. Its token is cancelled when the caller has left.
    /// </param>
    internal InstanceListener(string name, Func<CancellationToken, Task<bool>> open)
    {
        this.name = name;
        this.open = open;
        // Made here, so that the pipe exists as soon as the listener does.
        var first = CreatePipe(name);
        var stopped = stop.Token;
        _ = Task.Run(() => AcceptAsync(first, stopped));
    }

    internal static NamedPipeServerStream CreatePipe(string name) => new(name, PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Installation.Options);

    public void Dispose() => stop.Cancel();

    private async Task AcceptAsync(NamedPipeServerStream pipe, CancellationToken stopped)
    {
        try
        {
            while (!stopped.IsCancellationRequested)
            {
                try { await pipe.WaitForConnectionAsync(stopped); }
                // A caller can be gone before it is accepted. The next one gets a new instance.
                catch (IOException)
                {
                    pipe.Dispose();
                    pipe = CreatePipe(name);
                    continue;
                }
                var connected = pipe;
                pipe = CreatePipe(name);
                _ = ServeAsync(connected, stopped);
            }
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested) { }
        finally { pipe.Dispose(); }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stopped)
    {
        using var connection = pipe;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        limit.CancelAfter(Patience);
        try
        {
            await pipe.WriteAsync(BitConverter.GetBytes(Environment.ProcessId), limit.Token);
            var request = new byte[1];
            await pipe.ReadExactlyAsync(request, limit.Token);
            if (request[0] != OpenWindow) return;
            // From here on the caller decides how long it waits: a window can take as long as a cold start.
            limit.CancelAfter(Timeout.InfiniteTimeSpan);
            // Nothing more is sent. This read ends when the caller hangs up, which it does when it stops waiting.
            var caller = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            var gone = WatchAsync(pipe, caller);
            var opened = await open(caller.Token).WaitAsync(caller.Token);
            limit.CancelAfter(Patience);
            await pipe.WriteAsync(new[] { opened ? Opened : Refused }, limit.Token);
            // The caller reads the answer and hangs up.
            await gone;
        }
        // The caller left, said nothing in time, or AL is ending.
        catch (Exception failure) when (failure is IOException or OperationCanceledException) { }
    }

    private static async Task WatchAsync(PipeStream pipe, CancellationTokenSource caller)
    {
        try { _ = await pipe.ReadAsync(new byte[1], caller.Token); }
        catch (Exception failure) when (failure is IOException or OperationCanceledException
            or ObjectDisposedException) { }
        await caller.CancelAsync();
    }
}
