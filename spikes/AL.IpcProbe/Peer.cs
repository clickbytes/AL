using System.IO.Pipes;

namespace AL.IpcProbe;

internal interface IPeer
{
    ValueTask<byte[]> Call(byte[] command, CancellationToken ct);
    ValueTask<byte[]> Receive(CancellationToken ct);
}

internal sealed class LocalPeer(DataSource data) : IPeer
{
    private readonly Session session = new(data, null);
    public ValueTask<byte[]> Call(byte[] command, CancellationToken ct) => session.Handle(command, ct);
    public ValueTask<byte[]> Receive(CancellationToken ct) => data.Next(ct);
}

internal sealed class PipePeer(Stream control, Stream data) : IPeer
{
    public async ValueTask<byte[]> Call(byte[] command, CancellationToken ct)
    {
        await Frames.Write(control, command, ct);
        return await Frames.Read(control, Frames.JsonLimit, ct);
    }

    public ValueTask<byte[]> Receive(CancellationToken ct) => Frames.Read(data, DataSource.Size + 4, ct);
}

internal static class Worker
{
    public const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    public static async Task Run(string name, byte[] seed, CancellationToken ct)
    {
        using var control = new NamedPipeClientStream(".", name, PipeDirection.InOut, Options);
        using var output = new NamedPipeClientStream(".", name + "-data", PipeDirection.Out, Options);
        await control.ConnectAsync(ct);
        await output.ConnectAsync(ct);
        var session = new Session(new DataSource(seed), output);
        while (!session.Stopped)
        {
            var command = await Frames.Read(control, Frames.JsonLimit, ct);
            var response = await session.Handle(command, ct);
            await Frames.Write(control, response, ct);
        }
    }
}
