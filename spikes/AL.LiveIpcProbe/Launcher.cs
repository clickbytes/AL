using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace AL.LiveIpcProbe;

internal sealed record ObservationSet(string Mode, int OwnerPid, int OwnerExit, OwnerLog Owner, Result Client,
    string CaptureMode, double OwnerCpuMs, double FinalizeMs);

internal static partial class Launcher
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

    private static void CheckPeer(NamedPipeServerStream pipe, Process owner)
    {
        if (GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint pid) == 0 || pid != owner.Id || owner.HasExited)
            throw new InvalidDataException("Unexpected pipe peer");
    }

    public static async Task<ObservationSet> Run(string mode, string history, CancellationToken ct)
    {
        string name = "al-live-" + Guid.NewGuid().ToString("N");
        using var control = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            Wire.Options, 4096, 4096);
        using var data = new NamedPipeServerStream(name + "-data", PipeDirection.In, 1, PipeTransmissionMode.Byte,
            Wire.Options, 4096, 4096);
        using var owner = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            ArgumentList = { "owner", name, Path.GetFullPath(history) },
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        }) ?? throw new IOException("Owner failed to start");
        try
        {
            var captured = owner.StandardOutput.ReadToEndAsync(ct);
            await Task.WhenAll(control.WaitForConnectionAsync(ct), data.WaitForConnectionAsync(ct));
            CheckPeer(control, owner);
            CheckPeer(data, owner);
            var result = await new Experiment(control, data).Run(mode, ct);
            var watch = Stopwatch.StartNew();
            await owner.WaitForExitAsync(ct);
            double cpuMs = owner.TotalProcessorTime.TotalMilliseconds;
            control.Dispose();
            data.Dispose();
            double finalize = watch.Elapsed.TotalMilliseconds;
            if (owner.ExitCode != 0) throw new InvalidDataException($"Owner exit {owner.ExitCode}");
            var transcript = JsonSerializer.Deserialize<OwnerLog>(await captured)
                ?? throw new InvalidDataException("No owner evidence");
#if POLL
            const string modeName = "poll";
#else
            const string modeName = "signal";
#endif
            return new(mode, owner.Id, owner.ExitCode, transcript, result, modeName, cpuMs, finalize);
        }
        finally
        {
            if (!owner.HasExited) { control.Dispose(); data.Dispose(); }
            if (!owner.HasExited && !owner.WaitForExit(10000))
            {
                Console.Error.WriteLine("Owner cleanup deadline exceeded, forcing close");
                owner.Kill();
                if (!owner.WaitForExit(5000)) throw new TimeoutException("Owner cleanup unconfirmed");
            }
        }
    }
}
