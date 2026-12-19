using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Extensions;

public enum ExtensionMessageKind { Hello, HelloAck, Invoke, Result, Drain, Drained }

public sealed record ExtensionMessage(ExtensionMessageKind Kind, string Id, int Major, int Minor, Guid Generation,
    Guid? InvocationId = null, string? Operation = null, string? Error = null, int BinaryLength = 0);

public sealed record ExtensionFrame(ExtensionMessage Message, byte[] Binary);

public static class ExtensionProtocol
{
    public const int MaximumMetadataBytes = 16 * 1024;
    public const int MaximumBinaryBytes = 64 * 1024;

    // The caller owns stream lifetime and serializes frames in each direction.
    public static async Task WriteAsync(Stream stream, ExtensionMessage message, ReadOnlyMemory<byte> binary = default,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(message);
        if (message.BinaryLength != 0 && message.BinaryLength != binary.Length)
            throw new InvalidDataException("extension_binary_length");
        message = message with { BinaryLength = binary.Length };
        Validate(message);
        var metadata = JsonSerializer.SerializeToUtf8Bytes(message, ExtensionProtocolJson.Default.ExtensionMessage);
        if (metadata.Length > MaximumMetadataBytes) throw new InvalidDataException("extension_metadata_limit");
        var header = new byte[sizeof(int)];
        await WriteBlockAsync(stream, header, metadata, cancellation).ConfigureAwait(false);
        if (!binary.IsEmpty)
            await WriteBlockAsync(stream, header, binary, cancellation).ConfigureAwait(false);
        await stream.FlushAsync(cancellation).ConfigureAwait(false);
    }

    public static async Task<ExtensionFrame> ReadAsync(Stream stream, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
        var size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size is <= 0 or > MaximumMetadataBytes) throw new InvalidDataException("extension_metadata_limit");
        var metadata = new byte[size];
        await stream.ReadExactlyAsync(metadata, cancellation).ConfigureAwait(false);
        ExtensionMessage message;
        try
        {
            message = JsonSerializer.Deserialize(metadata, ExtensionProtocolJson.Default.ExtensionMessage)
                ?? throw new InvalidDataException("extension_empty_metadata");
        }
        catch (JsonException failure)
        {
            throw new InvalidDataException("extension_invalid_metadata", failure);
        }
        Validate(message);
        if (message.BinaryLength == 0) return new(message, []);
        await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
        if (BinaryPrimitives.ReadInt32LittleEndian(header) != message.BinaryLength)
            throw new InvalidDataException("extension_binary_length");
        var binary = new byte[message.BinaryLength];
        await stream.ReadExactlyAsync(binary, cancellation).ConfigureAwait(false);
        return new(message, binary);
    }

    private static async Task WriteBlockAsync(Stream stream, byte[] header, ReadOnlyMemory<byte> content,
        CancellationToken cancellation)
    {
        BinaryPrimitives.WriteInt32LittleEndian(header, content.Length);
        await stream.WriteAsync(header, cancellation).ConfigureAwait(false);
        await stream.WriteAsync(content, cancellation).ConfigureAwait(false);
    }

    private static void Validate(ExtensionMessage message)
    {
        if (!Name(message.Id) || message.Generation == Guid.Empty ||
            message.Major is <= 0 or > ushort.MaxValue || message.Minor is < 0 or > ushort.MaxValue ||
            message.BinaryLength is < 0 or > MaximumBinaryBytes)
            throw new InvalidDataException("extension_invalid_metadata");

        var valid = message.Kind switch
        {
            ExtensionMessageKind.Hello or ExtensionMessageKind.HelloAck or
                ExtensionMessageKind.Drain or ExtensionMessageKind.Drained =>
                message is { InvocationId: null, Operation: null, Error: null, BinaryLength: 0 },
            ExtensionMessageKind.Invoke =>
                message.InvocationId is { } id && id != Guid.Empty && OperationName(message.Operation) && message.Error is null,
            ExtensionMessageKind.Result =>
                message.InvocationId is { } id && id != Guid.Empty && OperationName(message.Operation) &&
                (message.Error is null || Name(message.Error) && message.BinaryLength == 0),
            _ => false,
        };
        if (!valid) throw new InvalidDataException("extension_invalid_message");
    }

    private static bool Name(string? value) => value is { Length: > 0 and <= 128 } &&
        char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool OperationName(string? value)
    {
        if (value is not { Length: > 0 and <= 128 }) return false;
        var marker = value.IndexOf('@');
        return marker > 0 && marker + 1 < value.Length && Name(value[..marker]) &&
            value[marker + 1] is >= '1' and <= '9' && value[(marker + 1)..].All(char.IsAsciiDigit);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, MaxDepth = 4,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ExtensionMessage))]
internal sealed partial class ExtensionProtocolJson : JsonSerializerContext;
