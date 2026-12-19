using System.Diagnostics;
using System.Threading.Channels;

namespace AL.StreamProbe;

internal sealed record Sent(int Accepted, int Written, int MaxQueued, int Waits, double MaxWaitMs);

internal sealed class Feed(Scenario config, int id)
{
    private readonly Channel<byte[]> queue = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(Scenario.Capacity) { SingleReader = true, SingleWriter = true });
    private int accepted, written, maxQueued, waits;
    private double maxWait;

    public int Position => Volatile.Read(ref accepted);
    public Sent End => new(accepted, written, maxQueued, waits, maxWait);

    public async Task Produce(Stopwatch timer, CancellationToken token)
    {
        try
        {
            for (int seq = 0; seq < config.Frames; seq++)
            {
                await Scenario.Until(timer, (seq + 1) * 1000.0 / config.PerSecond, token);
                var frame = Scenario.Frame(id, seq);
                if (!queue.Writer.TryWrite(frame))
                {
                    maxQueued = Scenario.Capacity;
                    waits++;
                    long start = Stopwatch.GetTimestamp();
                    await queue.Writer.WriteAsync(frame, token);
                    maxWait = Math.Max(maxWait, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
                Volatile.Write(ref accepted, seq + 1);
                maxQueued = Math.Max(maxQueued, queue.Reader.Count);
            }
        }
        finally { queue.Writer.TryComplete(); }
    }

    public async ValueTask<byte[]> Take(CancellationToken token)
    {
        var bytes = await queue.Reader.ReadAsync(token);
        written++;
        return bytes;
    }

    public async Task Pipe(Stream stream, CancellationToken token)
    {
        for (int i = 0; i < config.Frames; i++)
            await stream.WriteAsync(await Take(token), token);
    }
}
