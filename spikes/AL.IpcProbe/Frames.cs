using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.IpcProbe;

internal sealed record Request(int Id, string Op, int Width);
internal sealed record Ack(int Id, int Width, int Accepted, int Depth);

[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Ack))]
internal partial class Wire : JsonSerializerContext;

internal static class Frames
{
    public const int JsonLimit = 512;

    public static async ValueTask Write(Stream stream, byte[] payload, CancellationToken ct)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, ct);
        await stream.WriteAsync(payload, ct);
    }

    public static async ValueTask<byte[]> Read(Stream stream, int limit, CancellationToken ct)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, ct);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size <= 0 || size > limit)
            throw new InvalidDataException("frame_size");
        byte[] data = new byte[size];
        // Force non-aligned reads even if the pipe has buffered a complete frame.
        for (int i = 0; i < size; i += 4093)
            await stream.ReadExactlyAsync(data.AsMemory(i, Math.Min(size - i, 4093)), ct);
        return data;
    }

    public static async Task CheckFailures()
    {
        try
        {
            await Read(new MemoryStream([1, 2, 0, 0]), JsonLimit, default);
            throw new Exception("accepted oversized frame");
        }
        catch (InvalidDataException) { }
        try
        {
            await Read(new MemoryStream([2, 0, 0, 0, 42]), JsonLimit, default);
            throw new Exception("accepted incomplete frame");
        }
        catch (EndOfStreamException) { }
    }
}
