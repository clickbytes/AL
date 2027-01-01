using System.Diagnostics;
using System.IO.Pipes;

/// <summary>Another process at one end of a pipe, run from a folder of the check.</summary>
internal sealed class PeerProcess : IDisposable
{
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private readonly Process process;

    private PeerProcess(Process process) => this.process = process;

    /// <summary>The child: holds its end of the pipe until the parent closes the input.</summary>
    internal static async Task ServeAsync(string role, string name)
    {
        using PipeStream pipe = role == "listen"
            ? new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options)
            : new NamedPipeClientStream(".", name, PipeDirection.InOut, Options);
        if (pipe is NamedPipeServerStream server)
        {
            Console.WriteLine("ready");
            await server.WaitForConnectionAsync();
        }
        else
        {
            await ((NamedPipeClientStream)pipe).ConnectAsync(30000);
            Console.WriteLine("ready");
        }
        await Console.In.ReadLineAsync();
    }

    internal static async Task<PeerProcess> StartAsync(string executable, string role, string name, CancellationToken ct)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            ArgumentList = { "--peer", role, name }
        };
        var peer = new PeerProcess(Process.Start(start) ?? throw new InvalidOperationException("no peer process"));
        try
        {
            if (await peer.process.StandardOutput.ReadLineAsync(ct) != "ready")
                throw new InvalidOperationException($"the peer did not start: {executable}");
            return peer;
        }
        catch
        {
            peer.Dispose();
            throw;
        }
    }

    internal void Exit()
    {
        if (process.HasExited) return;
        process.StandardInput.Close();
        if (process.WaitForExit(CheckLimits.Hang)) return;
        process.Kill();
        process.WaitForExit();
    }

    public void Dispose()
    {
        Exit();
        process.Dispose();
    }
}
