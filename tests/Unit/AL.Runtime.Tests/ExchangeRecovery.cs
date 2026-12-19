using AL.Runtime;
using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using AL.Runtime.Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class ExchangeRecovery
{
    internal static async Task Run(CancellationToken ct)
    {
        using var self = Process.GetCurrentProcess();
        for (int series = 1; series <= 3; series++)
        {
            await using var host = RuntimeFactory.Create();
            await host.StartAsync(ct);
            var id = Guid.NewGuid();
            await using var session = new BrokerSession(id, host);
            var state = new Fixture(id, session, host.Get<DisplayModule>(RuntimeFactory.Display));
            for (int wave = 1; wave <= 5; wave++)
            {
                await state.Check(self, series, wave, false, ct);
                await state.Check(self, series, wave, true, ct);
            }
        }
        Console.WriteLine("PASS buffered exchanges, 3 generations, 30 recoveries, 540 service expirations");
    }

    private sealed class Fixture
    {
        private readonly Guid id;
        private readonly BrokerSession session;
        private readonly DisplayModule display;
        private readonly AuthenticatedPeer peer = new(7, 100);
        private readonly ConnectionBudget data = new(ConnectionBudget.Measurements);
        private readonly ConnectionBudget control = new(ConnectionBudget.Status);

        internal Fixture(Guid id, BrokerSession session, DisplayModule display)
        {
            this.id = id;
            this.session = session;
            this.display = display;
            session.Policy.Bootstrap(peer, BrokerPermission.Status | BrokerPermission.Measure);
        }

        private async Task Expire(bool statusOnly, CancellationToken ct)
        {
            long start = Stopwatch.GetTimestamp();
            using var input = new ExchangeBuffer([1]);
            try
            {
                await BrokerExchange.RunAsync(input, session, () => peer, statusOnly, ct);
                throw new Exception("Unexpected completion");
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested &&
                ex.CancellationToken.IsCancellationRequested && input.Length == 0)
            {
                if (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 3900)
                    throw new Exception("Service released too early");
            }
        }

        private async Task Complete(int value, CancellationToken ct)
        {
            var request = new Request(1, id, session.Generation, Guid.NewGuid(), peer.ProcessId,
                value == 0 ? "status" : "measure", value == 0 ? null : new(value, 1), 2000);
            using var input = new ExchangeBuffer(await ExchangeBuffer.Encode(request, ct));
            var lane = value == 0 ? control : data;
            var work = BrokerExchange.RunAsync(input, session, () => peer, value == 0, ct);
            lane.Track(work);
            await work;
            await lane.CollectAsync();
            BrokerClient.Validate(request, await input.Response(ct), Environment.ProcessId);
        }

        internal async Task Check(Process self, int series, int wave, bool full, CancellationToken ct)
        {
            int before = display.Last;
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 16; i++) data.Track(Expire(false, ct));
            if (full)
                for (int i = 0; i < 4; i++) control.Track(Expire(true, ct));
            if (data.Available || control.Available == full)
                throw new Exception("Incorrect initial budget");

            int ok = 0, busy = 0;
            long first = -1;
            var elapsed = new List<long>();
            while (true)
            {
                await data.CollectAsync();
                await control.CollectAsync();
                if (display.Last != before || !session.IsIdle)
                    throw new Exception("Unexpected work");
                if (data.IsIdle && control.IsIdle) break;
                if (watch.ElapsedMilliseconds >= 6000) throw new Exception("Deadline missed");
                elapsed.Add(watch.ElapsedMilliseconds);
                if (control.Available)
                {
                    if (first < 0) first = watch.ElapsedMilliseconds;
                    await Complete(0, ct);
                    ok++;
                }
                else busy++;
                await Task.Delay(250, ct);
            }
            long empty = watch.ElapsedMilliseconds;
            if (first < 0) first = empty;
            int marker = series * 100 + wave * 2 + (full ? 1 : 0);
            await Complete(marker, ct);
            await Complete(0, ct);
            long recovered = watch.ElapsedMilliseconds;
            if (empty < 3900 || recovered > 6000 || !session.IsIdle || !data.IsIdle || !control.IsIdle ||
                display.Last != marker || (full ? busy == 0 : busy != 0 || ok == 0))
                throw new Exception("Buffered recovery failed");
            self.Refresh();
            Console.WriteLine($"BUFFER series={series} generation={session.Generation:D} wave={wave} " +
                $"expired={(full ? 20 : 16)} busy={busy} ok={ok} ticks={string.Join(',', elapsed)} " +
                $"firstMs={first} emptyMs={empty} recoveredMs={recovered} marker={marker} " +
                $"handles={self.HandleCount} commit={self.PrivateMemorySize64}");
        }
    }
}
