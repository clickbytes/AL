using System.Net;
using System.Net.Sockets;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class SshLoopbackChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await using var client = await SessionClient.OpenAsync(ct);
        Console.WriteLine("Connected to the isolated AL host.");
        var terminal = await client.CreateSshAsync(new SshDestination("127.0.0.1", Port: port), 80, 24, null, ct);
        Console.WriteLine($"Created SSH terminal {terminal.Id}.");
        try
        {
            using var peer = await listener.AcceptTcpClientAsync(ct);
            await peer.GetStream().WriteAsync("SSH-2.0-AL_loopback\r\n"u8.ToArray(), ct);
            using var reader = new StreamReader(peer.GetStream());
            if (await reader.ReadLineAsync(ct) is not { } banner || !banner.StartsWith("SSH-2.0-OpenSSH", StringComparison.Ordinal))
                throw new InvalidOperationException("ssh_client_banner");
            Console.WriteLine("PASS Windows OpenSSH connected to the isolated loopback listener.");
            await client.CloseAsync(terminal.Id, terminal.Epoch, ct);
        }
        finally { listener.Stop(); }
    }
}
