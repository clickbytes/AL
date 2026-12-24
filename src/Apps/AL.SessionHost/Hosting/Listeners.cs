using System.Diagnostics;
using System.IO.Pipes;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed class Listeners(string control, string data, Func<NamedPipeServerStream, Process> authenticate,
    ClientRegistry clients, OwnerLifetime lifetime, Func<string, NamedPipeServerStream>? createPipe = null)
{
    private readonly Func<string, NamedPipeServerStream> create = createPipe ?? CreatePipe;

    internal Task[] Start(CancellationToken ct) => [AcceptAsync(false, ct), AcceptAsync(true, ct)];

    // A listener that cannot listen ends the host with its own exit code, so its failure is recorded here.
    internal static async Task EndAsync(Task[] workers)
    {
        try { await Task.WhenAll(workers); }
        catch (Exception failure) { HostFailures.Report("host.listen", failure); }
    }

    // The next instance exists before a connected one is handed over, so the name never lacks one. If no instance
    // can be created, the task fails and the host ends rather than stay unreachable.
    private async Task AcceptAsync(bool isData, CancellationToken stop)
    {
        var name = isData ? data : control;
        var open = new List<Task>();
        using var serving = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var pipe = create(name);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try { await pipe.WaitForConnectionAsync(stop); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (IOException)
                {
                    // The peer left before it was accepted.
                    var replacement = create(name);
                    await pipe.DisposeAsync();
                    pipe = replacement;
                    continue;
                }
                var following = create(name);
                // Counted before the hand-over, so the host cannot expire between accepting and serving.
                if (!lifetime.TryEnter())
                {
                    await following.DisposeAsync();
                    break;
                }
                var connected = pipe;
                pipe = following;
                open.RemoveAll(task => task.IsCompleted);
                open.Add(Task.Run(() => ServeAsync(connected, isData, serving.Token), CancellationToken.None));
            }
        }
        catch
        {
            // The host only learns of this once the open connections have ended.
            await serving.CancelAsync();
            throw;
        }
        finally
        {
            await pipe.DisposeAsync();
            await Task.WhenAll(open);
        }
    }

    private static NamedPipeServerStream CreatePipe(string name) => new(name, PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, Installation.Options);

    // Never faults: a failed exchange ends this connection and nothing else.
    private async Task ServeAsync(NamedPipeServerStream pipe, bool isData, CancellationToken stop)
    {
        var admitted = false;
        try
        {
            await using (pipe)
            {
                using var peer = authenticate(pipe);
                admitted = true;
                await clients.ServeAsync(pipe, peer, isData, stop);
            }
        }
        catch (Exception failure)
        {
            // A peer that leaves and a stop of the host are ordinary ends. Before the peer is admitted, an I/O failure
            // is a file of the installation that cannot be read.
            if (failure is not OperationCanceledException && !(admitted && failure is IOException))
                HostFailures.Report(isData ? "data.connection" : "control.connection", failure);
        }
        finally { lifetime.Leave(); }
    }
}
