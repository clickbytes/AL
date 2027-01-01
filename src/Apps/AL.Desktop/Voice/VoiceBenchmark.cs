namespace AL.Desktop;

internal readonly record struct VoiceResult(VoiceTimings Timings, string? Warning)
{
    internal string Description => Timings.CpuUs == 0 ? Warning ?? "No result" : $"{Timings.Description} {Warning}".Trim();
}

// Invoked from the desktop dispatcher. A single benchmark is shared by all settings windows.
internal static class VoiceBenchmark
{
    internal static readonly bool Installed = VoiceWorker.Installed(VoiceDevice.GPU);
    private static Task<VoiceResult>? running;
    private static bool checkedCache;
    private static VoiceTimings? cached;
    private static string CacheFile => Path.Combine(AssistantOptions.Root, "voice-timing.txt");
    private static string Identity(VoiceAdapter device)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Voice");
        return string.Join('|', device.Name, device.TotalMiB, Environment.ProcessorCount,
            File.GetLastWriteTimeUtc(Path.Combine(root, "al-voice.exe")).Ticks,
            File.GetLastWriteTimeUtc(Path.Combine(root, "cuda", "onnxruntime_providers_cuda.dll")).Ticks,
            File.GetLastWriteTimeUtc(Path.Combine(root, "cuda", "parakeet", "encoder.fp16.onnx")).Ticks);
    }

    internal static VoiceTimings? Cached
    {
        get
        {
            if (checkedCache || !Installed) return cached;
            checkedCache = true;
            try
            {
                if (VoiceHardware.Read() is { } device && File.Exists(CacheFile) &&
                    File.ReadAllLines(CacheFile) is [var identity, var cpu, var gpu] && identity == Identity(device) &&
                    long.TryParse(cpu, out var c) && long.TryParse(gpu, out var g) &&
                    c is > 0 and < 60_000_000 && g is > 0 and < 60_000_000) cached = new(c, g);
            }
            catch (Exception e) when (AssistantOptions.Expected(e)) { }
            return cached;
        }
    }

    internal static bool Busy => running is { IsCompleted: false };
    internal static event Action<Task<VoiceResult>>? Started;

    internal static Task<VoiceResult> RunAsync()
    {
        if (Busy) return running!;
        VoiceRuntime.Clear();
        running = RunCoreAsync();
        Started?.Invoke(running);
        return running;
    }

    private static async Task<VoiceResult> RunCoreAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        long cpu = 0;
        try
        {
            cpu = await VoiceWorker.MeasureAsync(VoiceDevice.CPU, limit.Token);
            if (!Installed) return new(new(cpu, 0), "Optional CUDA package missing.");
            if (VoiceHardware.Read() is not { } device) return new(new(cpu, 0), "NVIDIA driver unavailable.");
            if (device.FreeMiB < VoiceDevices.StartMiB) return new(new(cpu, 0), "Not enough free GPU memory.");
            var gpu = await VoiceWorker.MeasureAsync(VoiceDevice.GPU, limit.Token);
            var result = new VoiceTimings(cpu, gpu);
            cached = result;
            checkedCache = true;
            VoiceRuntime.AllowGpuRetry();
            try
            {
                Directory.CreateDirectory(AssistantOptions.Root);
                File.WriteAllLines(CacheFile, [Identity(device), cpu.ToString(), gpu.ToString()]);
            }
            catch (Exception e) when (AssistantOptions.Expected(e))
            {
                return new(result, "Result available until AL closes.");
            }
            return new(result, null);
        }
        catch (Exception e) when (AssistantOptions.Expected(e) || e is OperationCanceledException or InvalidOperationException)
        {
            return new(new(cpu, 0), cpu == 0 ? "CPU benchmark unavailable." : "CUDA unavailable. Check the driver and package.");
        }
    }
}
