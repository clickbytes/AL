using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed class Listeners(Installation installation, ClientRegistry clients, OwnerLifetime lifetime)
{

    internal Task[] Start(CancellationToken ct) =>
        Enumerable.Range(0, 12).SelectMany(_ => new[] { ListenAsync(false, ct), ListenAsync(true, ct) }).ToArray();

    private async Task ListenAsync(bool data, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(data ? installation.Data : installation.Control,
                PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, Installation.Options);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                if (!lifetime.TryEnter()) return;
                try
                {
                    using var peer = installation.Authenticate(pipe);
                    await clients.ServeAsync(pipe, peer, data, stop);
                }
                finally { lifetime.Leave(); }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or OperationCanceledException or Win32Exception or JsonException or InvalidOperationException
                or ExternalException or ArgumentException)
            {
                // A failed exchange ends this lane. Never include PTY contents in diagnostics.
            }
        }
    }
}
