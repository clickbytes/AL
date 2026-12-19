using AL.Runtime;
using AL.Runtime.Modules;
using Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class ReceiverChecks
{
    internal static async Task Run(CancellationToken ct)
    {
        using var self = Process.GetCurrentProcess();
        for (int series = 1; series <= 3; series++)
        {
            await using var host = RuntimeFactory.Create();
            await host.StartAsync(ct);
            var display = host.Get<DisplayModule>(RuntimeFactory.Display);
            await using var receiver = new ReceiverFixture(host);
            await receiver.Send(0, ct);
            for (int cycle = 1; cycle <= 5; cycle++)
            {
                await Check(self, receiver, display, series, cycle, false, ct);
                await Check(self, receiver, display, series, cycle, true, ct);
            }
            if (receiver.Expired != 180 || receiver.Staged != 180)
                throw new Exception("Unaccounted notifications");
        }
        Console.WriteLine("PASS 30 receiver recoveries, 540 complete requests staged, 540 expirations");
    }

    private static async Task Check(Process self, ReceiverFixture receiver, DisplayModule display,
        int series, int cycle, bool both, CancellationToken ct)
    {
        int initial = receiver.Expired;
        int previous = display.Last;
        int count = both ? 20 : 16;
        var elapsed = Stopwatch.StartNew();
        var pending = new List<Task>();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(6000);
        var token = deadline.Token;
        async Task Observe(int value)
        {
            try
            {
                await receiver.Send(value, token);
                throw new Exception("Unexpected result from paused exchange");
            }
            catch (EndOfStreamException) { }
        }

        receiver.PauseReceiver = true;
        try
        {
            for (int i = 0; i < count; i++)
            {
                var call = Observe(i < 16 ? 800+i : 0);
                pending.Add(call);
                while (receiver.Staged < initial + i + 1)
                {
                    if (call.IsCompleted) throw new Exception("Premature disconnect", call.Exception);
                    await Task.Delay(1, token);
                }
            }
        }
        finally { receiver.PauseReceiver = false; }

        string outcome;
        try
        {
            await receiver.Send(0, token);
            outcome = "ok";
        }
        catch (ModuleError e) when (e.Message == "owner_busy") { outcome = e.Message; }
        if (outcome != (both ? "owner_busy" : "ok") || receiver.Expired != initial)
            throw new Exception("Control observation");
        await Task.WhenAll(pending).WaitAsync(token);
        long closed = elapsed.ElapsedMilliseconds;
        if (display.Last != previous || receiver.Expired - initial != count || !receiver.IsIdle)
            throw new Exception("Outstanding work or unrequested effect");
        int marker = series*100 + cycle*2 + (both ? 1 : 0);
        var measurement = await receiver.Send(marker, token);
        var status = await receiver.Send(0, token);
        long recovered = elapsed.ElapsedMilliseconds;
        if (closed < 3900 || recovered > 6000 || display.Last != marker || !receiver.IsIdle ||
            measurement.RequestId == status.RequestId || measurement.OwnerPid != self.Id ||
            status.OwnerPid != self.Id || measurement.Generation != receiver.Generation ||
            status.Generation != receiver.Generation)
            throw new Exception("Recovery or owner mismatch");
        self.Refresh();
        Console.WriteLine($"RECEIVER series={series} generation={receiver.Generation:D} cycle={cycle} " +
            $"pid={self.Id} born={self.StartTime.ToUniversalTime().Ticks} expired={count} control={outcome} " +
            $"closedMs={closed} recoveredMs={recovered} marker={marker} m={measurement.RequestId:D} " +
            $"s={status.RequestId:D} handles={self.HandleCount} commit={self.PrivateMemorySize64}");
    }
}
