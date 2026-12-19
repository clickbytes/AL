using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using AL.Session.Contracts;

namespace AL.Session.Transport;

public sealed record Request(string Op, Guid RequestId, Guid Generation, Guid Client,
    Guid Session = default, long Epoch = 0, string? Text = null,
    int Columns = 0, int Rows = 0, long After = -1, [property: JsonRequired] int Version = 1, long Sequence = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Domain = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CliLaunchRequest? Cli = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExtensionControl? Extension = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkingDirectory = null);

public sealed record Reply(Guid RequestId, Guid Generation, Guid Client,
    string? Error = null, SessionInfo[]? Sessions = null, SessionInfo? Info = null,
    TerminalFrame? Frame = null, [property: JsonRequired] int Version = 1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Shells = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TerminalResourceSnapshot? Resources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TerminalDomainSnapshot[]? Domains = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RootSlotLimit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RootReservedSlots = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CliVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExtensionControlResult? Extension = null);

[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Reply))]
[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false, RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
internal partial class ProtocolJson : JsonSerializerContext;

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
