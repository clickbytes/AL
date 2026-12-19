using AL.Runtime;
using AL.Runtime.Broker;
using AL.Runtime.ConsoleApi;
using Modules;
using System.IO.Pipes;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerPressure
{
    private sealed class Stalled : IHandler<ReadMeasurement,Measured>
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Calls;

        public async Task<Measured> HandleAsync(ReadMeasurement request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Entered.TrySetResult();
            await Release.Task; // intentionally ignores caller cancellation
            return new(1,1);
        }
    }

    internal static async Task Run(CancellationToken ct)
    {
        await Partial(ct);
        await Saturation(ct);
        await VerifyTimeout(ct);
        await TransportBurst(ct);
    }

    // ListenAsync runs directly in this fixture, without an election marker.
    // With a pinned generation the production connector must surface a missed
    // 100 ms connect as owner_unavailable, without starting or retrying an owner.
    private static async Task TransportBurst(CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host);
        var server = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromMilliseconds(500), ct);
        var attempts = Enumerable.Range(0, 16).Select(_ => BrokerConnector.ConnectAsync(endpoint,
            new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
                Environment.ProcessId, "measure", new(1, 1), 2000), ct)).ToArray();
        try
        {
            // Hold all successes open until every connection has been attempted.
            var pipes = await Task.WhenAll(attempts);
            foreach (var pipe in pipes)
            {
                using var owner = endpoint.Authenticate(pipe);
                if (owner.Id != Environment.ProcessId) throw new Exception("Unexpected transport owner");
            }
        }
        finally
        {
            var connected = 0;
            for (var i = 0; i < attempts.Length; i++)
            {
                var attempt = attempts[i];
                if (attempt.IsCompletedSuccessfully)
                {
                    connected++;
                    attempt.Result.Dispose();
                }
                else Console.Error.WriteLine($"TransportBurst client={i} error={attempt.Exception?.GetBaseException().Message ?? "cancelled"}");
            }
            Console.WriteLine($"TransportBurst connectBudgetMs=100 connected={connected}/{attempts.Length}");
            await server.WaitAsync(ct);
        }
    }

    private static async Task VerifyTimeout(CancellationToken ct)
    {
        var gate = new Stalled();
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host, gate);
        var server = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromMilliseconds(400), ct);
        Request Make(int budget) => new(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
            Environment.ProcessId, "measure", new(1,1), budget);
        try
        {
            var active = Timeout();
            await gate.Entered.Task.WaitAsync(ct);
            await active;
            // Fill the waiting slots, then exceed them. Every caller times out.
            await Task.WhenAll(Enumerable.Range(0,7).Select(_ => Timeout()));
            await Task.Delay(650, ct);
            if (session.IsIdle || server.IsCompleted || gate.Calls != 1)
                throw new Exception("Abandoned work released admission");
            var status = Make(1000) with { Operation = "status", Grid = null };
            var reply = await BrokerClient.CallAsync(endpoint, status, ct);
            if (reply.Generation != session.Generation) throw new Exception("Lost owner");
            using (var pipe = new NamedPipeClientStream(".", endpoint.Name, PipeDirection.InOut, Endpoint.Options))
            {
                await pipe.ConnectAsync(300, ct);
                await Wire.WriteAsync(pipe, Make(2000), Wire.Json.Request, ct);
                // One active call and four cancelled slots remain. The sixth call
                // has been parsed and is waiting to enter the full mailbox.
                using var observed = CancellationTokenSource.CreateLinkedTokenSource(ct);
                observed.CancelAfter(600);
                while (session.Outstanding != 6) await Task.Delay(5, observed.Token);
            }
            using var dropped = CancellationTokenSource.CreateLinkedTokenSource(ct);
            dropped.CancelAfter(600);
            while (session.Outstanding != 5) await Task.Delay(5, dropped.Token);
        }
        finally { gate.Release.TrySetResult(); }
        await server.WaitAsync(ct);
        if (!session.IsIdle || gate.Calls != 1) throw new Exception("Abandoned request executed");

        async Task Timeout()
        {
            try { await BrokerClient.CallAsync(endpoint, Make(100), ct); throw new Exception("Missing timeout"); }
            catch (ModuleError e) when (e.Message == "timeout") { }
        }
    }

    private static async Task Saturation(CancellationToken ct)
    {
        var gate = new Stalled();
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host, gate);
        var server = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromMilliseconds(500), ct);
        Request Make() => new(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
            Environment.ProcessId, "measure", new(1,1), 2000);
        async Task<bool> Send((NamedPipeClientStream Pipe, Request Message) client)
        {
            try { await BrokerClient.ExchangeAsync(endpoint, client.Pipe, client.Message, ct); return true; }
            catch (ModuleError e) when (e.Message == "not_admitted") { return false; }
        }

        var connections = new List<(NamedPipeClientStream Pipe, Request Message)>(16);
        Task<bool>[] clients = [];
        int outstanding = 0, refused = 0, completed = 0;
        try
        {
            // Stage connections one by one. No request is sent until all 16
            // streams are ready. Each exchange still verifies the owner and reply.
            for (int i = 0; i < 16; i++)
            {
                var request = Make();
                connections.Add((await BrokerConnector.ConnectAsync(endpoint, request, ct), request));
            }
            clients = connections.Select(Send).ToArray();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(1200);
            await gate.Entered.Task.WaitAsync(limit.Token);
            do
            {
                await Task.Delay(5, limit.Token);
                foreach (var client in clients)
                    if (client.IsFaulted || client.IsCanceled) await client;
                outstanding = session.Outstanding;
                refused = clients.Count(c => c.IsCompletedSuccessfully && !c.Result);
            } while (outstanding != 8 || refused != 8);
            var status = Make() with { Operation = "status", Grid = null };
            await BrokerClient.CallAsync(endpoint, status, ct);
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine($"Saturation connected={connections.Count}/16 outstanding={session.Outstanding} refused={refused} error={failure.Message}");
            throw;
        }
        finally
        {
            gate.Release.TrySetResult();
            try { completed = (await Task.WhenAll(clients)).Count(ok => ok); }
            finally
            {
                foreach (var connection in connections) connection.Pipe.Dispose();
                await server.WaitAsync(ct);
            }
        }
        Console.WriteLine($"Saturation outstanding={outstanding} refused={refused} status=ok completed={completed}");
        if (completed != 8 || outstanding != 8 || refused != 8 || gate.Calls != 8)
            throw new Exception("Status blocked or admission lost");
    }

    private static async Task Partial(CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host);
        var server = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromMilliseconds(500), ct);
        var peers = new List<NamedPipeClientStream>();
        string outcome;
        try
        {
            using (var wrongLane = new NamedPipeClientStream(".", endpoint.StatusName, PipeDirection.InOut, Endpoint.Options))
            {
                await wrongLane.ConnectAsync(500, ct);
                var invalid = new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
                    Environment.ProcessId, "measure", new(4,5), 2000);
                await Wire.WriteAsync(wrongLane, invalid, Wire.Json.Request, ct);
                if (await wrongLane.ReadAsync(new byte[1], ct) != 0 ||
                    host.Get<AL.Runtime.Modules.DisplayModule>(RuntimeFactory.Display).Last != 0)
                    throw new Exception("Status pipe performed a measurement");
            }
            for (int i = 0; i < 16; i++)
            {
                var pipe = new NamedPipeClientStream(".", endpoint.Name, PipeDirection.InOut, Endpoint.Options);
                peers.Add(pipe);
                await pipe.ConnectAsync(500, ct);
                await pipe.WriteAsync(new byte[] { 1 }, ct);
            }
            var status = new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
                Environment.ProcessId, "status", null, 2000);
            try
            {
                await BrokerClient.CallAsync(endpoint, status, ct);
                outcome = "ok";
            }
            catch (ModuleError e) { outcome = e.Message; }
        }
        finally { foreach (var pipe in peers) pipe.Dispose(); }
        await server.WaitAsync(ct);
        Console.WriteLine($"Partial peers={peers.Count} status={outcome}");
        if (outcome != "ok") throw new Exception("Status blocked by partial frames");
    }
}
