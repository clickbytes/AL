using AL.IpcProbe;
using System.IO.Pipes;
using System.Text.Json;

namespace AL.LiveIpcProbe;

internal sealed record Command(int Id, string Op, short Width, short Height);
internal sealed record Reply(int Id, int Seen, LoadStats Load, Cleanup? Stop);

internal static class Wire
{
    internal const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static async Task<T> Read<T>(Stream stream, CancellationToken ct) where T : class =>
        JsonSerializer.Deserialize<T>(await Frames.Read(stream, 512, ct))
            ?? throw new InvalidDataException("Null frame");

    public static async Task Write<T>(Stream stream, T value, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        if (bytes.Length > 512) throw new InvalidDataException("Excessive control frame size");
        await Frames.Write(stream, bytes, ct);
    }
}
