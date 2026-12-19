using AL.Runtime;
using AL.Runtime.Broker;
using AL.Runtime.Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerConnectionFlow
{
    internal static async Task Run(CancellationToken ct)
    {
        using var self = Process.GetCurrentProcess();
        var ids = new HashSet<Guid>();
        for (int series = 1; series <= 3; series++)
        {
            var endpoint = new Endpoint(Guid.NewGuid());
            await using var host = RuntimeFactory.Create();
            await host.StartAsync(ct);
            var display = host.Get<DisplayModule>(RuntimeFactory.Display);
            var handler = new BrokerFlow.Barrier(new MeasureAndRead(RuntimeFactory.CreateMeasurement(host), display));
            await using var session = new BrokerSession(endpoint.Instance, host, handler);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var listen = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromSeconds(2), lifetime.Token);
            async Task Send(int n)
            {
                var request = new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(), self.Id,
                    n == 0 ? "status" : "measure", n == 0 ? null : new(n, 1), 2000);
                if (!ids.Add(request.RequestId)) throw new Exception("Repeated request");
                var reply = await BrokerClient.CallAsync(endpoint, request, ct);
                if (reply.OwnerPid != self.Id || reply.Generation != session.Generation)
                    throw new Exception("Changed owner");
            }

            try
            {
                for (int wave = 1; wave <= 5; wave++)
                {
                    handler.Reset();
                    int start = 1000 * series + 100 * wave;
                    var first = Send(start);
                    Task second;
                    var times = new List<long>();
                    try
                    {
                        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2), ct);
                        second = Send(start + 1);
                        using var accepted = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        accepted.CancelAfter(500);
                        while (session.Outstanding != 2) await Task.Delay(1, accepted.Token);
                        var clock = Stopwatch.StartNew();
                        for (int i = 0; i < 4; i++)
                        {
                            await Send(0);
                            times.Add(clock.ElapsedMilliseconds);
                            if (session.Outstanding != 2 || handler.Effects.Count != 0 ||
                                first.IsCompleted || second.IsCompleted)
                                throw new Exception("Work changed during status");
                            await Task.Delay(250, ct);
                        }
                    }
                    finally { handler.Release.TrySetResult(); }
                    var drain = Stopwatch.StartNew();
                    await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(6), ct);
                    await Send(start + 2);
                    await Send(0);
                    if (!session.IsIdle || display.Last != start + 2 || drain.ElapsedMilliseconds > 6000 ||
                        !handler.Effects.SequenceEqual([start, start + 1, start + 2]))
                        throw new Exception("Incorrect effect sequence or incomplete drain");
                    self.Refresh();
                    Console.WriteLine($"PIPE series={series} generation={session.Generation:D} wave={wave} " +
                        $"effects={string.Join(',', handler.Effects)} controlMs={string.Join(',', times)} " +
                        $"drainMs={drain.ElapsedMilliseconds} handles={self.HandleCount} commit={self.PrivateMemorySize64}");
                    await Task.Delay(250, ct);
                }
                await listen.WaitAsync(TimeSpan.FromSeconds(6), ct);
            }
            finally
            {
                lifetime.Cancel();
                try { await listen; }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            }
        }
        if (ids.Count != 120) throw new Exception("Missing replies");
        Console.WriteLine("PASS 120 correlated replies, 45 measurements, 75 status, 3 idle exits");
    }
}
