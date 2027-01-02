namespace AL.Desktop;

internal readonly record struct VoiceResult(VoiceTimings Timings, string? Warning)
{
    internal string Description => Timings.CpuUs == 0 ? Warning ?? "No result" : $"{Timings.Description} {Warning}".Trim();
}

/// <summary>What the choice of a device takes from the measurement.</summary>
internal interface IVoiceBenchmark
{
    /// <summary>The optional GPU package is there.</summary>
    bool Installed { get; }
    VoiceTimings? Cached { get; }
    bool Busy { get; }
    /// <summary>A measurement is about to need the memory of the GPU.</summary>
    event Action? Starting;
    /// <summary>Both devices were measured, so the GPU works.</summary>
    event Action? Measured;
    Task<VoiceResult> RunAsync();
}

// Invoked from the desktop dispatcher. A single benchmark is shared by all settings windows.
internal sealed class VoiceBenchmark : IVoiceBenchmark
{
    public bool Installed { get; } = VoiceWorker.Installed(VoiceDevice.GPU);
    private Task<VoiceResult>? running;
    private CancellationTokenSource? active;
    private bool checkedCache;
    private VoiceTimings? cached;
    private static string CacheFile => Path.Combine(AssistantOptions.Root, "voice-timing.txt");
    private static string Identity(VoiceAdapter device)
    {
        var root = VoiceWorker.PackageRoot;
        return string.Join('|', device.Name, device.TotalMiB, Environment.ProcessorCount,
            File.GetLastWriteTimeUtc(Path.Combine(root, "al-voice.exe")).Ticks,
            File.GetLastWriteTimeUtc(Path.Combine(root, "cuda", "onnxruntime_providers_cuda.dll")).Ticks,
            File.GetLastWriteTimeUtc(Path.Combine(root, "cuda", "parakeet", "encoder.fp16.onnx")).Ticks);
    }

    public VoiceTimings? Cached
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

    public bool Busy => running is { IsCompleted: false };
    public event Action? Starting, Measured;
    internal event Action<Task<VoiceResult>>? Started;

    public Task<VoiceResult> RunAsync()
    {
        if (Busy) return running!;
        Starting?.Invoke();
        running = RunCoreAsync();
        Started?.Invoke(running);
        return running;
    }

    internal void Stop() => active?.Cancel();

    private async Task<VoiceResult> RunCoreAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        active = limit;
        long cpu = 0;
        try
        {
            cpu = await VoiceWorker.MeasureAsync(VoiceDevice.CPU, limit.Token);
            limit.Token.ThrowIfCancellationRequested();
            if (!Installed) return new(new(cpu, 0), "Optional CUDA package missing.");
            if (VoiceHardware.Read() is not { } device) return new(new(cpu, 0), "NVIDIA driver unavailable.");
            if (device.FreeMiB < VoiceDevices.StartMiB) return new(new(cpu, 0), "Not enough free GPU memory.");
            var gpu = await VoiceWorker.MeasureAsync(VoiceDevice.GPU, limit.Token);
            limit.Token.ThrowIfCancellationRequested();
            var result = new VoiceTimings(cpu, gpu);
            cached = result;
            checkedCache = true;
            Measured?.Invoke();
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
        finally { active = null; }
    }
}
