using AL.Runtime;
using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using AL.Runtime.ConsoleApi;
using AL.Runtime.Modules;
using Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerFlow
{
    internal sealed class Barrier(IHandler<ReadMeasurement,Measured> inner) : IHandler<ReadMeasurement,Measured>
    {
        internal TaskCompletionSource Started = null!;
        internal TaskCompletionSource Release = null!;
        internal readonly List<int> Effects = [];

        internal void Reset()
        {
            Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Effects.Clear();
        }

        public async Task<Measured> HandleAsync(ReadMeasurement request, CancellationToken ct)
        {
            Started.TrySetResult();
            await Release.Task.WaitAsync(ct);
            var result = await inner.HandleAsync(request, ct);
            Effects.Add(result.Cells);
            return result;
        }
    }

    internal static async Task Run(CancellationToken ct)
    {
        using var self = Process.GetCurrentProcess();
        var peer = new AuthenticatedPeer(self.Id, self.StartTime.ToUniversalTime().Ticks);
        var ids = new HashSet<Guid>();
        for (int series = 1; series <= 3; series++)
        {
            var id = Guid.NewGuid();
            await using var host = RuntimeFactory.Create();
            await host.StartAsync(ct);
            var display = host.Get<DisplayModule>(RuntimeFactory.Display);
            var handler = new Barrier(new MeasureAndRead(RuntimeFactory.CreateMeasurement(host), display));
            await using var session = new BrokerSession(id, host, handler);
            session.Policy.Bootstrap(peer, BrokerPermission.Status | BrokerPermission.Measure);
            async Task<bool> Send(int n)
            {
                var request = new Request(1, id, session.Generation, Guid.NewGuid(), self.Id,
                    n == 0 ? "status" : "measure", n == 0 ? null : new(n, 1), 2000);
                if (!ids.Add(request.RequestId)) throw new Exception("Repeated request");
                var reply = await session.HandleAsync(request, peer, ct);
                try { BrokerClient.Validate(request, reply, self.Id); }
                catch (ModuleError e) when (n != 0 && e.Message == "not_admitted") { return false; }
                return true;
            }

            for (int wave = 1; wave <= 5; wave++)
            {
                int start = 1000 * series + 100 * wave;
                handler.Reset();
                var batch = new List<Task<bool>> { Send(start) };
                var times = new List<long>();
                var watch = Stopwatch.StartNew();
                try
                {
                    await handler.Started.Task.WaitAsync(ct);
                    for (int i = 1; i < 16; i++) batch.Add(Send(start + i));
                    for (int i = 0; i < 4; i++)
                    {
                        if (session.Outstanding != 8 || handler.Effects.Count != 0 ||
                            batch.Count(t => t.IsCompletedSuccessfully && !t.Result) != 8)
                            throw new Exception("Admission changed");
                        await Send(0);
                        times.Add(watch.ElapsedMilliseconds);
                        await Task.Delay(250, ct);
                    }
                }
                finally { handler.Release.TrySetResult(); }
                var drain = Stopwatch.StartNew();
                bool[] results = await Task.WhenAll(batch).WaitAsync(TimeSpan.FromSeconds(6), ct);
                int[] expected = Enumerable.Range(0, 16).Where(i => results[i]).Select(i => start + i).ToArray();
                if (expected.Length != 8 || !session.IsIdle || !handler.Effects.Order().SequenceEqual(expected))
                    throw new Exception("Unexpected measurements");
                if (!await Send(start + 16) || !await Send(0) || display.Last != start + 16 ||
                    !session.IsIdle || handler.Effects.Count != 9 || drain.ElapsedMilliseconds > 6000)
                    throw new Exception("Control after drain");
                self.Refresh();
                Console.WriteLine($"FLOW series={series} generation={session.Generation:D} wave={wave} " +
                    $"effects={string.Join(',', handler.Effects)} refused=8 controlMs={string.Join(',', times)} " +
                    $"drainMs={drain.ElapsedMilliseconds} handles={self.HandleCount} commit={self.PrivateMemorySize64}");
                await Task.Delay(250, ct);
            }
        }
        if (ids.Count != 330) throw new Exception("Missing replies");
        Console.WriteLine("PASS 330 correlated replies, 135 measurements, 120 refusals, 75 status");
    }
}
