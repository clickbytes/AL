using AL.Runtime;
using AL.Runtime.Broker;
using Modules;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerRecovery
{
    internal static async Task Run(CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        using var registered = OwnerElection.TryRegister(endpoint) ?? throw new Exception("Test owner busy");
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host);
        var server = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromSeconds(1), ct);
        var peers = new List<NamedPipeClientStream>();
        var status = new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
            Environment.ProcessId, "status", null, 1500);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(6));
        var elapsed = Stopwatch.StartNew();
        try
        {
            for (int i = 0; i < 20; i++)
            {
                string address = i < 16 ? endpoint.Name : endpoint.StatusName;
                var pipe = new NamedPipeClientStream(".", address, PipeDirection.InOut, Endpoint.Options);
                peers.Add(pipe);
                await pipe.ConnectAsync(500, limit.Token);
                await pipe.WriteAsync(new byte[] { 1 }, limit.Token);
            }
            try { await BrokerClient.CallAsync(endpoint, status, ct); throw new Exception("Unexpected status"); }
            catch (ModuleError e) when (e.Message == "owner_busy") { }
            var ends = await Task.WhenAll(peers.Select(p => p.ReadAsync(new byte[1], limit.Token).AsTask()));
            if (ends.Any(bytes => bytes != 0)) throw new Exception("Unexpected response to partial frame");
            long ms = elapsed.ElapsedMilliseconds;
            if (ms < 3900 || ms > 6000) throw new Exception("Unexpected read deadline");
            var measurement = status with { Operation = "measure", Grid = new(7,3), RequestId = Guid.NewGuid() };
            await BrokerClient.CallAsync(endpoint, measurement, ct);
            await BrokerClient.CallAsync(endpoint, status with { RequestId = Guid.NewGuid() }, ct);
            Console.WriteLine($"Recovery initial=owner_busy closed={ends.Length} ms={ms} sameGeneration=true");
        }
        finally { foreach (var pipe in peers) pipe.Dispose(); }
        await server.WaitAsync(ct);
    }
}
