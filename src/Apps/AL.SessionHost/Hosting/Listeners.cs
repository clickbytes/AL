using System.Diagnostics;
using System.IO.Pipes;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed class Listeners(string control, string data, Func<NamedPipeServerStream, Process> authenticate,
    ClientRegistry clients, OwnerLifetime lifetime)
{
    internal Task[] Start(CancellationToken ct) =>
        Enumerable.Range(0, 12).SelectMany(_ => new[] { ListenAsync(false, ct), ListenAsync(true, ct) }).ToArray();

    private async Task ListenAsync(bool isData, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(isData ? data : control,
                PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, Installation.Options);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                if (!lifetime.TryEnter()) return;
                try
                {
                    using var peer = authenticate(pipe);
                    await clients.ServeAsync(pipe, peer, isData, stop);
                }
                finally { lifetime.Leave(); }
            }
            // A failed exchange ends this connection and nothing else.
            catch (Exception failure)
            {
                // A peer that leaves and a stop of the host are ordinary ends.
                if (failure is not (IOException or OperationCanceledException))
                    HostFailures.Report(isData ? "data.connection" : "control.connection", failure);
            }
        }
    }
}
