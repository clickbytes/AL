using System.IO.Pipes;
using AL.IpcProbe;

namespace AL.LiveIpcProbe;

internal sealed record OwnerLog(TerminalStart Start, byte[] Transcript, bool Cancelled);

internal static class Owner
{
    public static async Task<OwnerLog> Run(string name, string history, CancellationToken ct)
    {
        using var control = new NamedPipeClientStream(".", name, PipeDirection.InOut, Wire.Options);
        using var data = new NamedPipeClientStream(".", name + "-data", PipeDirection.Out, Wire.Options);
        await Task.WhenAll(control.ConnectAsync(ct), data.ConnectAsync(ct));
        using var terminal = new TerminalSession(history);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var load = new LoadPipe(data, terminal.Start.Seed);
        Task? pumping = null;
        int nextId = 1;
        try
        {
            while (true)
            {
                var command = await Wire.Read<Command>(control, ct);
                if (command.Id != nextId++) throw new InvalidDataException("Request sequence");
                int seen = 0;
                switch (command.Op)
                {
                    case "resize":
                        seen = terminal.Resize(command.Width, command.Height);
                        break;
                    case "begin" when pumping == null:
                        pumping = load.Pump(cancel.Token);
                        break;
                    case "status":
                        break;
                    case "stop" or "abort" when pumping != null:
                        var cleanup = terminal.Stop();
                        bool abort = command.Op == "abort";
                        if (abort) cancel.Cancel();
                        bool cancelled = false;
                        try { await pumping; }
                        catch (OperationCanceledException) when (abort && !ct.IsCancellationRequested)
                        { cancelled = true; }
                        pumping = null;
                        if (cancelled != abort || !abort && load.Snapshot().Sent != DataSource.Count)
                            throw new InvalidDataException("Unexpected end of stream");
                        await Wire.Write(control, new Reply(command.Id, seen, load.Snapshot(), cleanup), ct);
                        return new OwnerLog(terminal.Start, terminal.Transcript, cancelled);
                    default:
                        throw new InvalidDataException("Unsupported operation or state");
                }
                await Wire.Write(control, new Reply(command.Id, seen, load.Snapshot(), null), ct);
            }
        }
        finally
        {
            cancel.Cancel();
            if (pumping != null)
            {
                try { await pumping; }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            }
        }
    }
}
