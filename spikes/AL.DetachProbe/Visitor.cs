using System.IO.Pipes;
using System.Text.Json;

namespace AL.PtyProbe;

internal static class Visitor
{
    internal static async Task<int> Run(string endpoint, int parent, CancellationToken ct)
    {
        var line = await Console.In.ReadLineAsync(ct);
        var hello = JsonSerializer.Deserialize<Hello>(line!) ?? throw new InvalidDataException();
        using var pipe = new NamedPipeClientStream(".", endpoint, PipeDirection.InOut, Protocol.Options);
        await pipe.ConnectAsync(5000, ct);
        Protocol.Authorize(pipe, parent, server: false);
        await Protocol.Write(pipe, hello, ct);
        var welcome = await Protocol.Read<Welcome>(pipe, ct);
        if (welcome.Status != "ok")
            return welcome.State == null && welcome.Current == null && welcome.Status is "cursor" or "identity" or "version" or "sequence" ? 9 : 8;
        if (welcome.Current != hello.Reference || welcome.Current.Owner.Pid != parent)
            throw new InvalidDataException("Session changed");
        var state = welcome.State!;
        Protocol.Validate(state, hello.Offset);
        var receipt = new Receipt(Environment.ProcessId, state.Data.Offset, state.Screen.Tick, hello.Key, hello.Step);
        await Protocol.Write(pipe, receipt, ct);
        var echo = await Protocol.Read<Echo>(pipe, ct);
        Protocol.Validate(echo.State, receipt.Offset);
        if (echo.Marker != $"DETACH-ACK:{hello.Step}:{hello.Key}:DONE" ||
            !echo.State.Screen.Contains(echo.Marker) || echo.State.Screen.Tick < receipt.Tick ||
            echo.State.Data.Missing != 0)
            throw new InvalidDataException("No matching screen update");
        await Protocol.Write(pipe, echo.State.Data.Offset, ct);
        return (await Protocol.Read<string>(pipe, ct)) == "detach" ? 0 : 7;
    }
}
