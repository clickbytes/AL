using System.Diagnostics;
using System.Text.Json;

namespace AL.IpcProbe;

internal sealed class Experiment(IPeer peer, byte[] seed)
{
    private int id;
    private long controlBytes;
    private readonly Receiver receiver = new(peer, seed);

    public async Task<Result> Run(CancellationToken ct)
    {
        for (int i = 0; i < 30; i++) await Call("resize", ct);
        Sample idle = await Measure(ct);
        await Call("begin", ct);
        Ack before;
        Ack after;
        double stallMs;
        do
        {
            before = await Call("resize", ct);
            var start = Stopwatch.GetTimestamp();
            await Task.Delay(55, ct);
            after = await Call("resize", ct);
            stallMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        } while (before.Depth != DataSource.Capacity || before.Accepted != after.Accepted);

        Sample paused = await Measure(ct);
        if (paused.Accepted != before.Accepted || paused.Depth != DataSource.Capacity)
            throw new Exception("producer progressed during pause");
        var transfer = Task.Run(() => receiver.Run(ct), ct);
        while (receiver.Received == 0 && !transfer.IsCompleted) await Task.Yield();
        int startedAt = receiver.Received;
        Sample loaded = await Measure(ct);
        int endedAt = receiver.Received;
        var result = await transfer;
        Ack stop = await Call("stop", ct);
        if (stop.Depth != 0 || stop.Accepted != DataSource.Count) throw new Exception("not drained");
        return new Result(id, controlBytes, stallMs, startedAt, endedAt, idle, paused, loaded, result);
    }

    private async Task<Sample> Measure(CancellationToken ct)
    {
        double[] us = new double[120];
        Ack? last = null;
        for (int i = 0; i < us.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            last = await Call("resize", ct);
            us[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (us[i] > 2_000_000) throw new TimeoutException("control exceeded two seconds");
        }
        double[] sorted = us.Order().ToArray();
        return new Sample(sorted[59], sorted[113], sorted[^1], last!.Accepted, last.Depth, us);
    }

    private async ValueTask<Ack> Call(string op, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        int width = op == "resize" ? 80 + id % 40 : 0;
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(new Request(++id, op, width), Wire.Default.Request);
        var response = await peer.Call(json, deadline.Token);
        var ack = JsonSerializer.Deserialize(response, Wire.Default.Ack) ?? throw new InvalidDataException();
        if (ack.Id != id || (op == "resize" && ack.Width != width))
            throw new InvalidDataException("wrong acknowledgement");
        controlBytes += json.Length + response.Length;
        return ack;
    }
}

internal sealed record Sample(double P50Us, double P95Us, double MaxUs, int Accepted, int Depth, double[] Us);
internal sealed record Result(int Commands, long JsonBytes, double StallMs, int LoadedStartFrame,
    int LoadedEndFrame, Sample Idle, Sample Paused, Sample Loaded, Transfer Data);
