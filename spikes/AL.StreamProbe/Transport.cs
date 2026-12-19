using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.StreamProbe;

internal sealed partial class Transport : IDisposable
{
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private readonly List<PipeStream> pipes = [];
    internal Stream Control => pipes[0];
    internal Stream[] Data => pipes.Skip(1).ToArray();

    [LibraryImport("kernel32")]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle handle, out uint pid);

    [LibraryImport("kernel32")]
    private static partial int GetNamedPipeServerProcessId(SafePipeHandle handle, out uint pid);

    internal void Listen(string name, int sessions)
    {
        for (int i = 0; i <= sessions; i++)
            pipes.Add(new NamedPipeServerStream(name + i, i == 0 ? PipeDirection.InOut : PipeDirection.In,
                1, PipeTransmissionMode.Byte, Options, 4096, 4096));
    }

    internal async Task Accept(Process owner, CancellationToken ct)
    {
        foreach (NamedPipeServerStream server in pipes)
        {
            await server.WaitForConnectionAsync(ct);
            if (GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) == 0 ||
                pid != owner.Id || owner.HasExited)
                throw new InvalidDataException("Unexpected producer");
        }
    }

    internal async Task Serve(string name, uint parentPid, Scenario config, CancellationToken ct)
    {
        for (int i = 0; i <= config.Sessions; i++)
        {
            var client = new NamedPipeClientStream(".", name + i,
                i == 0 ? PipeDirection.InOut : PipeDirection.Out, Options);
            pipes.Add(client);
            await client.ConnectAsync(5000, ct);
            if (GetNamedPipeServerProcessId(client.SafePipeHandle, out uint pid) == 0 || pid != parentPid)
                throw new InvalidDataException("Unexpected consumer");
        }
        var producer = new Producer(config, Data);
        while (true)
        {
            var request = await Protocol.Read<Request>(Control, ct);
            var reply = await producer.Execute(request, ct);
            await Protocol.Send(Control, reply, ct);
            if (reply.End != null) return;
        }
    }

    public void Dispose()
    {
        foreach (var pipe in pipes) pipe.Dispose();
        pipes.Clear();
    }
}
