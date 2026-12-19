using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AL.Session.Transport;

public static class Wire
{
    private const int RequestLimit = 128 * 1024;
    private const int ReplyLimit = 8 * 1024 * 1024;

    public static Task SendAsync(Stream pipe, Request request, CancellationToken ct) =>
        SendAsync(pipe, request, ProtocolJson.Default.Request, RequestLimit, ct);
    public static Task SendAsync(Stream pipe, Reply reply, CancellationToken ct) =>
        SendAsync(pipe, reply, ProtocolJson.Default.Reply, ReplyLimit, ct);
    public static Task<Request> ReadRequestAsync(Stream pipe, CancellationToken ct) =>
        ReadAsync(pipe, ProtocolJson.Default.Request, RequestLimit, ct);
    public static Task<Reply> ReadReplyAsync(Stream pipe, CancellationToken ct) =>
        ReadAsync(pipe, ProtocolJson.Default.Reply, ReplyLimit, ct);

    private static async Task<T> ReadAsync<T>(Stream pipe, JsonTypeInfo<T> type, int limit, CancellationToken ct)
    {
        byte[] header = new byte[4];
        await pipe.ReadExactlyAsync(header, ct);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size <= 0 || size > limit) throw new InvalidDataException("frame_size");
        byte[] payload = GC.AllocateUninitializedArray<byte>(size);
        await pipe.ReadExactlyAsync(payload, ct);
        return JsonSerializer.Deserialize(payload, type) ?? throw new InvalidDataException("empty_frame");
    }

    private static async Task SendAsync<T>(Stream pipe, T value, JsonTypeInfo<T> type, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        buffer.Position = 4;
        using (var json = new Utf8JsonWriter(buffer))
            JsonSerializer.Serialize(json, value, type);
        int size = checked((int)buffer.Length - 4);
        if (size > limit) throw new InvalidDataException("frame_size");
        BinaryPrimitives.WriteInt32LittleEndian(buffer.GetBuffer(), size);
        await pipe.WriteAsync(buffer.GetBuffer().AsMemory(0, size + 4), ct);
    }
}
