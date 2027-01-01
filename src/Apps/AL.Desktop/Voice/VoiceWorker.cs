using System.Diagnostics;
using System.Text;

namespace AL.Desktop;

// One process owns one recognizer. A successful FINAL is followed by a fresh ARMED boundary.
internal sealed class VoiceWorker : IDisposable
{
    internal VoiceDevice Device { get; }
    internal Process Process { get; }
    private bool armed;

    internal VoiceWorker(VoiceDevice device)
    {
        Device = device;
        Process = Start(device, "--mic");
    }

    private static string DirectoryFor(VoiceDevice device) => device == VoiceDevice.GPU
        ? Path.Combine(AppContext.BaseDirectory, "Voice", "cuda")
        : Path.Combine(AppContext.BaseDirectory, "Voice");

    internal static bool Installed(VoiceDevice device)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var dir = DirectoryFor(device);
        string[] models = device == VoiceDevice.GPU
            ? ["encoder.fp16.onnx", "decoder.onnx", "joiner.onnx", "tokens.txt"]
            : ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];
        return File.Exists(Path.Combine(dir, "al-voice.exe")) &&
            File.Exists(Path.Combine(dir, "sherpa-onnx-c-api.dll")) && File.Exists(Path.Combine(dir, "onnxruntime.dll")) &&
            (device != VoiceDevice.GPU || File.Exists(Path.Combine(dir, "onnxruntime_providers_cuda.dll"))) &&
            models.All(name => File.Exists(Path.Combine(dir, "parakeet", name)));
    }

    internal static string Provider(VoiceDevice device) => device == VoiceDevice.GPU ? "cuda" : "cpu";

    private static Process Start(VoiceDevice device, string mode)
    {
        var dir = DirectoryFor(device);
        var start = new ProcessStartInfo(Path.Combine(dir, "al-voice.exe"))
        {
            WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { mode, "parakeet", Math.Clamp(Environment.ProcessorCount / 2, 1, 6).ToString(), Provider(device) }
        };
        return Process.Start(start) ?? throw new IOException("Cannot start voice recognition.");
    }

    internal static async Task<long> MeasureAsync(VoiceDevice device, CancellationToken token)
    {
        using var process = Start(device, "--benchmark");
        using var registration = token.Register(() => Stop(process));
        try
        {
            var line = await process.StandardOutput.ReadLineAsync(token);
            await process.WaitForExitAsync(token);
            if (process.ExitCode == 0 && line?.Split(' ') is ["BENCH", var provider, var time] &&
                provider == Provider(device) && long.TryParse(time, out var us) && us is > 0 and < 60_000_000) return us;
            throw new IOException($"{device} benchmark failed.");
        }
        finally { Stop(process); }
    }

    internal async Task<bool> ReadyAsync(Task stop, CancellationToken token)
    {
        if (!armed)
        {
            var next = Process.StandardOutput.ReadLineAsync(token).AsTask();
            if (await Task.WhenAny(stop, next) == stop) return false;
            if (await next != "ARMED " + Provider(Device))
                throw new IOException($"Could not prepare the {Device} speech model.");
            armed = true;
        }
        return !stop.IsCompleted && !token.IsCancellationRequested;
    }

    internal void Record()
    {
        if (!armed) throw new InvalidOperationException("Voice worker is still loading.");
        armed = false;
        Process.StandardInput.BaseStream.WriteByte((byte)'R');
        Process.StandardInput.BaseStream.Flush();
    }

    internal static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
    }

    public void Dispose()
    {
        Stop(Process);
        Process.Dispose();
    }
}
