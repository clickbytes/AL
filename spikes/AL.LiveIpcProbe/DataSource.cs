using System.Buffers.Binary;
using System.Threading.Channels;

namespace AL.LiveIpcProbe;

internal sealed class DataSource(byte[] seed)
{
    public const int Size = 16 * 1024;
    public const int Count = 2048;
    public const int Capacity = 4;
    private readonly Channel<byte[]> queue = Channel.CreateBounded<byte[]>(Capacity);
    private int accepted;
    private Task? producer;

    public int PreflightRefusals { get; private set; }
    public int PreflightCancellations { get; private set; }
    public int BackpressureWaits { get; private set; }
    public int Accepted => Volatile.Read(ref accepted);
    public int Depth => queue.Reader.Count;
    public ValueTask<byte[]> Next(CancellationToken ct) => queue.Reader.ReadAsync(ct);

    public async Task Start(CancellationToken ct)
    {
        if (producer != null) throw new InvalidOperationException("already started");
        for (int i = 0; i < Capacity; i++)
            if (!queue.Writer.TryWrite(Create(i))) throw new Exception("premature refusal");
        Volatile.Write(ref accepted, Capacity);
        var excess = Create(-1);
        if (queue.Writer.TryWrite(excess)) throw new Exception("overflow accepted");
        PreflightRefusals++;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pending = queue.Writer.WriteAsync(excess, cancel.Token);
        if (pending.IsCompleted) throw new Exception("expected blocked write");
        cancel.Cancel();
        try
        {
            await pending;
            throw new Exception("canceled write completed");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { PreflightCancellations++; }
        producer = Produce(ct);
    }

    private async Task Produce(CancellationToken ct)
    {
        try
        {
            for (int i = Capacity; i < Count; i++)
            {
                var pending = queue.Writer.WriteAsync(Create(i), ct);
                if (!pending.IsCompleted) BackpressureWaits++;
                await pending;
                Volatile.Write(ref accepted, i + 1);
            }
        }
        finally { queue.Writer.Complete(); }
    }

    public Task Finish() => producer ?? throw new InvalidOperationException("not started");

    private byte[] Create(int index)
    {
        var frame = new byte[Size + 4];
        BinaryPrimitives.WriteInt32LittleEndian(frame, index);
        int offset = index < 0 ? 0 : (index * Size) % seed.Length;
        int written = 0;
        while (written < Size)
        {
            int n = Math.Min(Size - written, seed.Length - offset);
            seed.AsSpan(offset, n).CopyTo(frame.AsSpan(4 + written));
            written += n;
            offset = 0;
        }
        return frame;
    }
}
