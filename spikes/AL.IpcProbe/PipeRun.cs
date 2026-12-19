using System.Diagnostics;
using System.IO.Pipes;

namespace AL.IpcProbe;

internal sealed record Run(Result Result, int? WorkerPid, double StartupMs, int? ExitCode);

internal static class PipeRun
{
    public static async Task<Run> Measure(string capture, byte[] seed, CancellationToken ct)
    {
        string name = $"al-probe-{Guid.NewGuid():N}";
        using var control = Server(name, PipeDirection.InOut);
        using var data = Server(name + "-data", PipeDirection.In);
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true,
            ArgumentList = { "worker", Path.GetFullPath(capture), name }
        };
        var watch = Stopwatch.StartNew();
        using var child = Process.Start(info) ?? throw new Exception("worker failed to start");
        try
        {
            await Task.WhenAll(control.WaitForConnectionAsync(ct), data.WaitForConnectionAsync(ct));
            watch.Stop();
            var result = await new Experiment(new PipePeer(control, data), seed).Run(ct);
            await child.WaitForExitAsync(ct);
            if (child.ExitCode != 0) throw new Exception($"worker exit {child.ExitCode}");
            return new Run(result, child.Id, watch.Elapsed.TotalMilliseconds, child.ExitCode);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                if (!child.WaitForExit(2000)) throw new TimeoutException("worker cleanup");
            }
        }
    }

    private static NamedPipeServerStream Server(string name, PipeDirection direction) =>
        new(name, direction, 1, PipeTransmissionMode.Byte, Worker.Options, 4096, 4096);
}
