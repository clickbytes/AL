using AL.Contracts;
using Modules;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AL.Runtime.Broker;

internal sealed record Request(int Protocol, Guid Instance, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] Guid? Generation, Guid RequestId,
    int ClientPid, string Operation, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CountCells? Grid, int BudgetMs);

internal sealed record Reply(Guid Instance, int OwnerPid, Guid Generation, Guid RequestId,
    JsonElement? Result = null, string? Error = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Reply))]
internal partial class WireJson : JsonSerializerContext;

internal static class Wire
{
    internal const int Limit = 4096;
    internal static readonly WireJson Json = new(new JsonSerializerOptions(WireJson.Default.Options)
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 8
    });

    internal static async Task<T> ReadAsync<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken ct)
        where T : class
    {
        byte[] prefix = new byte[4];
        await stream.ReadExactlyAsync(prefix, ct);
        int size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (size is < 1 or > Limit) throw new ModuleError("frame_size");
        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data, ct);
        try { return JsonSerializer.Deserialize(data, type) ?? throw new ModuleError("invalid_json"); }
        catch (JsonException) { throw new ModuleError("invalid_json"); }
    }

    internal static async Task WriteAsync<T>(Stream stream, T value, JsonTypeInfo<T> type, CancellationToken ct)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value, type);
        if (data.Length is < 1 or > Limit) throw new ModuleError("frame_size");
        byte[] frame = new byte[data.Length + 4];
        BinaryPrimitives.WriteInt32LittleEndian(frame, data.Length);
        data.CopyTo(frame, 4);
        await stream.WriteAsync(frame, ct);
    }
}
