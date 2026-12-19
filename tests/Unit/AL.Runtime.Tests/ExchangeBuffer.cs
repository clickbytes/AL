using AL.Runtime.Broker;

// In-memory, separate input/output. No Windows pipe, handle, or connection.
// Reaching the end of supplied bytes leaves the read pending until cancellation.
internal sealed class ExchangeBuffer(byte[] input, int delayMs = 0) : MemoryStream
{
    private int consumed;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (consumed == input.Length)
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("Infinite delay returned");
        }
        if (consumed == 0 && delayMs > 0) await Task.Delay(delayMs, ct);
        int count = Math.Min(Math.Min(input.Length - consumed, buffer.Length), 7);
        input.AsMemory(consumed, count).CopyTo(buffer);
        consumed += count;
        return count;
    }

    internal static async Task<byte[]> Encode(Request request, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Wire.WriteAsync(buffer, request, Wire.Json.Request, ct);
        return buffer.ToArray();
    }

    internal async Task<Reply> Response(CancellationToken ct)
    {
        using var source = new MemoryStream(ToArray());
        var reply = await Wire.ReadAsync(source, Wire.Json.Reply, ct);
        if (source.Position != source.Length) throw new Exception("More than one response");
        return reply;
    }
}
