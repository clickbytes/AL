using System.Diagnostics;
using System.Text;

namespace AL.Desktop;

/// <summary>How a worker is started. A replay takes its audio from AL in place of the microphone.</summary>
internal readonly record struct VoiceLaunch(VoiceDevice Device, bool Replay = false, bool CpuFallback = false);

/// <summary>A worker that can record: a process of al-voice, or a script in a check.</summary>
internal interface IVoiceWorker : IDisposable
{
    VoiceDevice Device { get; }
    VoiceProtocol Protocol { get; }
    bool Exited { get; }
    /// <summary>Ends the worker. Safe from any thread.</summary>
    void Stop();
}

// One process owns one recognizer. A successful FINAL is followed by a fresh ARMED boundary.
internal sealed class VoiceWorker : IVoiceWorker
{
    public VoiceDevice Device { get; }
    public VoiceProtocol Protocol { get; }
    internal Process Process { get; }
    public bool Exited => Process.HasExited;

    internal VoiceWorker(VoiceLaunch launch)
    {
        Device = launch.Device;
        Process = Start(Device, launch.Replay ? "--replay" : "--mic",
            launch.CpuFallback && Device == VoiceDevice.GPU);
        Protocol = new(Process.StandardInput.BaseStream, Process.StandardOutput.BaseStream);
    }

    // run.ps1 registers a new Desktop in a versioned runtime. A per-user package survives that switch.
    // Keep an adjacent package self-contained and never inherit the user's microphone tools in a test instance.
    internal static string PackageRoot { get; } = LocatePackage();

    private static string LocatePackage()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "Voice");
        if (DesktopDataFolder.Instance != Guid.Empty || Directory.Exists(bundled)) return bundled;
        var local = Path.Combine(DesktopDataFolder.Root, "Voice");
        return Path.IsPathFullyQualified(local) ? local : bundled;
    }

    private static string DirectoryFor(VoiceDevice device) => device == VoiceDevice.GPU
        ? Path.Combine(PackageRoot, "cuda")
        : PackageRoot;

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

    private static Process Start(VoiceDevice device, string mode, bool cpuFallback)
    {
        var dir = DirectoryFor(device);
        var start = new ProcessStartInfo(Path.Combine(dir, "al-voice.exe"))
        {
            WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { mode, "parakeet", Math.Clamp(Environment.ProcessorCount / 2, 1, 6).ToString(), Provider(device) }
        };
        // Relative to Voice/cuda. A path of the installation could hold letters that the worker cannot take.
        if (cpuFallback) start.ArgumentList.Add("../parakeet");
        return Process.Start(start) ?? throw new IOException("Cannot start voice recognition.");
    }

    internal static async Task<long> MeasureAsync(VoiceDevice device, CancellationToken token)
    {
        using var process = Start(device, "--benchmark", cpuFallback: false);
        using var registration = token.Register(() => Kill(process));
        try
        {
            var protocol = new VoiceProtocol(process.StandardInput.BaseStream, process.StandardOutput.BaseStream);
            var line = await protocol.TakeAsync(token);
            await process.WaitForExitAsync(token);
            if (process.ExitCode == 0 && line is { Kind: VoiceMessage.Benchmark } result &&
                result.Text == Provider(device)) return result.Value;
            throw new IOException($"{device} benchmark failed.");
        }
        finally { Kill(process); }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
    }

    public void Stop() => Kill(Process);

    public void Dispose()
    {
        Stop();
        Process.Dispose();
    }
}
