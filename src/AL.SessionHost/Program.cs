using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using AL.Session.Transport;

namespace AL.SessionHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 0) return 2;
        var installation = new Installation();
        using var election = new Mutex(false, installation.Name, out bool first);
        if (!first) return 0;
        var sessions = new SessionDirectory(new AL.Terminal.WindowsTerminalProvider(), new AL.Terminal.WindowsExtensionTerminalProvider());
        var lifetime = new OwnerLifetime(sessions, () => Environment.TickCount64);
        var listeners = new Listeners(installation, new ClientRegistry(sessions), lifetime);
        using var stop = new CancellationTokenSource();
        var workers = listeners.Start(stop.Token);
        try
        {
            while (true)
            {
                await Task.Delay(250);
                await sessions.ReapAsync();
                if (workers.Any(w => w.IsCompleted)) return 3;
                if (lifetime.TryExpire()) return 0;
            }
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(workers);
            await sessions.ReapAsync(all: true);
        }
    }
}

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
