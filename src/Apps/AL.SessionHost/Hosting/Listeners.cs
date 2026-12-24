using System.Diagnostics;
using System.IO.Pipes;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed class Listeners(string control, string data, Func<NamedPipeServerStream, Process> authenticate,
    ClientRegistry clients, OwnerLifetime lifetime)
{
    internal Task[] Start(CancellationToken ct) => [AcceptAsync(false, ct), AcceptAsync(true, ct)];

    // The next instance exists before a connected one is handed over, so the name never lacks one. If no instance
    // can be created, the task fails and the host ends rather than stay unreachable.
    private async Task AcceptAsync(bool isData, CancellationToken stop)
    {
        var open = new List<Task>();
        var pipe = Create(isData);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try { await pipe.WaitForConnectionAsync(stop); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (IOException)
                {
                    // The peer left before it was accepted.
                    var replacement = Create(isData);
                    await pipe.DisposeAsync();
                    pipe = replacement;
                    continue;
                }
                // Counted before the hand-over, so the host cannot expire between accepting and serving.
                if (!lifetime.TryEnter()) break;
                var following = Create(isData);
                var connected = pipe;
                pipe = following;
                open.RemoveAll(task => task.IsCompleted);
                open.Add(Task.Run(() => ServeAsync(connected, isData, stop), CancellationToken.None));
            }
        }
        finally
        {
            await pipe.DisposeAsync();
            await Task.WhenAll(open);
        }
    }

    private NamedPipeServerStream Create(bool isData) => new(isData ? data : control, PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Installation.Options);

    // Never faults: a failed exchange ends this connection and nothing else.
    private async Task ServeAsync(NamedPipeServerStream pipe, bool isData, CancellationToken stop)
    {
        try
        {
            await using (pipe)
            {
                using var peer = authenticate(pipe);
                await clients.ServeAsync(pipe, peer, isData, stop);
            }
        }
        catch (Exception failure)
        {
            // A peer that leaves and a stop of the host are ordinary ends.
            if (failure is not (IOException or OperationCanceledException))
                HostFailures.Report(isData ? "data.connection" : "control.connection", failure);
        }
        finally { lifetime.Leave(); }
    }
}
