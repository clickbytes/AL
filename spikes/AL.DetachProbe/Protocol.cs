using AL.IpcProbe;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed record Identity(uint Pid, string Born)
{
    internal static Identity Of(ProcessLease lease) => new(lease.Pid, lease.CreatedFileTime.ToString());
}

internal sealed record Descriptor(Guid Session, int Generation, Identity Owner, Identity Shell, Identity Child);
internal sealed record Hello(int Version, Descriptor Reference, int Offset, int Step, char Key);
internal sealed record Welcome(string Status, Descriptor? Current, Observation? State);
internal sealed record Receipt(int Client, int Offset, long Tick, char Key, int Step);
internal sealed record Echo(string Marker, Observation State);

internal static partial class Protocol
{
    internal const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    [LibraryImport("kernel32")]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle handle, out uint pid);

    [LibraryImport("kernel32")]
    private static partial int GetNamedPipeServerProcessId(SafePipeHandle handle, out uint pid);

    internal static void Authorize(PipeStream pipe, int expected, bool server)
    {
        uint pid;
        int ok = server ? GetNamedPipeClientProcessId(pipe.SafePipeHandle, out pid) :
                          GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid);
        if (ok == 0 || pid != expected) throw new InvalidDataException("Unexpected local peer");
    }

    internal static async Task<T> Read<T>(Stream stream, CancellationToken token) =>
        JsonSerializer.Deserialize<T>(await Frames.Read(stream, 32768, token)) ??
            throw new InvalidDataException("Empty control message");

    internal static ValueTask Write<T>(Stream pipe, T value, CancellationToken token) =>
        Frames.Write(pipe, JsonSerializer.SerializeToUtf8Bytes(value), token);

    internal static string Check(Hello request, Descriptor current, int length, int step)
    {
        if (request.Version != 1) return "version";
        if (request.Reference != current) return "identity";
        if (request.Offset < 0 || request.Offset > length) return "cursor";
        if (request.Step != step || !char.IsAsciiLetter(request.Key)) return "sequence";
        return "ok";
    }

    internal static void Validate(Observation state, int offset)
    {
        var p = state.Data;
        int first = Math.Max(0, p.Offset - Tail.Capacity);
        if (p.Offset < offset || p.Earliest != first || p.Missing != Math.Max(0, first - offset) ||
            p.Changes.Length != (offset < first ? 0 : p.Offset - offset) ||
            state.Screen.Lines.Length != 24 || state.Screen.Lines.Any(s => s.Length != 90) ||
            state.Screen.X is < 0 or >= 90 || state.Screen.Y is < 0 or >= 24 ||
            state.Screen.Tick <= 0 || state.Screen.History is < 0 or > 100)
            throw new InvalidDataException("Invalid attachment");
    }
}
