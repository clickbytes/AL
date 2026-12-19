using System.Text.Json;
using System.Threading.Channels;
using Modules;

namespace AL.AotProbe;

internal sealed class EventMailbox(ISubscriber<GridMeasured> subscriber)
{
    private readonly Channel<byte[]> queue = Channel.CreateBounded<byte[]>(1);

    public bool TryPublish(GridMeasured message) =>
        queue.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(message, ProbeJson.Default.GridMeasured));

    public async Task DeliverAsync(CancellationToken ct)
    {
        if (!queue.Reader.TryRead(out var bytes))
            throw new InvalidOperationException("empty_mailbox");

        var message = JsonSerializer.Deserialize(bytes, ProbeJson.Default.GridMeasured)
            ?? throw new JsonException();
        await subscriber.OnAsync(message, ct);
    }
}
