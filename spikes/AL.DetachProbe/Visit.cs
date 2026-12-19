using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace AL.PtyProbe;

internal sealed record VisitReport(int Pid, string Born, string Status, Hello Request, Observation? Welcome,
    Receipt? Receipt, Echo? Echo, int? Applied, bool Killed, int Exit, double ElapsedMs);

internal sealed class Visit(ConPty pty, Func<Descriptor> verify)
{
    internal async Task<VisitReport> Run(Hello request, int step, bool crash)
    {
        using var limit = new CancellationTokenSource(10000);
        var ct = limit.Token;
        var watch = Stopwatch.StartNew();
        string name = "al-attach-" + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            Protocol.Options, 4096, 4096);
        using var client = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            ArgumentList = { "client", name, Environment.ProcessId.ToString() },
            UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true
        }) ?? throw new IOException("Client start");
        try
        {
            using var lease = ProcessLease.Observe((uint)client.Id);
            var born = lease.CreatedFileTime.ToString();
            await client.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), ct);
            await pipe.WaitForConnectionAsync(ct);
            Protocol.Authorize(pipe, client.Id, server: true);
            var hello = await Protocol.Read<Hello>(pipe, ct);
            if (hello != request || client.HasExited) throw new InvalidDataException("Unexpected request");
            var current = verify();
            string status = Protocol.Check(hello, current, pty.Output.Length, step);
            Observation? state = status == "ok" ? pty.Output.Read(hello.Offset) : null;
            await Protocol.Write(pipe, new Welcome(status, state == null ? null : current, state), ct);
            Receipt? receipt = null;
            Echo? echo = null;
            int? applied = null;
            if (state != null)
            {
                receipt = await Protocol.Read<Receipt>(pipe, ct);
                if (receipt != new Receipt(client.Id, state.Data.Offset, state.Screen.Tick, hello.Key, step)
                    || verify() != current || client.HasExited)
                    throw new InvalidDataException("Wrong screen receipt");
                int offset = pty.Output.Length;
                pty.Send(hello.Key.ToString());
                string marker = $"DETACH-ACK:{step}:{hello.Key}:DONE";
                pty.Output.Expect(marker, offset);
                echo = new(marker, pty.Output.Read(receipt.Offset));
                await Protocol.Write(pipe, echo, ct);
                applied = await Protocol.Read<int>(pipe, ct);
                if (applied != echo.State.Data.Offset) throw new InvalidDataException("Wrong echo offset");
                if (crash) client.Kill();
                else await Protocol.Write(pipe, "detach", ct);
            }
            await client.WaitForExitAsync(ct);
            if (status != "ok" ? client.ExitCode != 9 : crash ? client.ExitCode == 0 : client.ExitCode != 0)
                throw new InvalidDataException($"Client exit {client.ExitCode}");
            return new(client.Id, born, status, hello, state, receipt, echo, applied, crash,
                client.ExitCode, watch.Elapsed.TotalMilliseconds);
        }
        finally
        {
            if (!client.HasExited)
            {
                client.Kill();
                if (!client.WaitForExit(5000)) throw new TimeoutException("Client cleanup");
            }
        }
    }
}
