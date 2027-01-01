using Avalonia.Threading;

namespace AL.Desktop;

// Desktop-dispatcher owned. Only idle processes are shared, never an active recording or its transcript.
internal static class VoiceRuntime
{
    private static VoiceWorker? idle;
    private static readonly Timer timer = new(_ => Dispatcher.UIThread.Post(CheckIdle));
    private static long expires, gpuRetryAt;
    private static bool calibrated;
    internal static string? LastBackend { get; set; }
    private static AssistantVoiceOptions Options => AssistantService.Shared.Voice;

    private static void CheckIdle()
    {
        if (idle is null || idle.Process.HasExited || Environment.TickCount64 >= expires ||
            idle.Device == VoiceDevice.GPU && VoiceHardware.Read() is not { FreeMiB: >= VoiceDevices.ReserveMiB })
            Clear();
    }

    internal static void Clear()
    {
        timer.Change(Timeout.Infinite, Timeout.Infinite);
        var previous = idle;
        idle = null;
        previous?.Dispose();
    }

    internal static void AllowGpuRetry() => gpuRetryAt = 0;
    internal static void FailedGpu() => gpuRetryAt = Environment.TickCount64 + 60_000;

    internal static void Prepare()
    {
        if (!Options.Warm || VoiceBenchmark.Busy || idle is not null) return;
        try { Park(Take(Options)); }
        catch (Exception e) when (AssistantOptions.Expected(e)) { }
    }

    internal static VoiceWorker Take(AssistantVoiceOptions options)
    {
        var gpu = options.Device != VoiceDevice.CPU && VoiceBenchmark.Installed;
        var adapter = gpu ? VoiceHardware.Read() : null;
        if (idle is not null && (idle.Process.HasExited || Environment.TickCount64 >= expires)) Clear();
        var device = VoiceDevices.Select(options, gpu ? VoiceBenchmark.Cached : null, adapter,
            gpu, idle?.Device == VoiceDevice.GPU, Environment.TickCount64 < gpuRetryAt);
        if (idle is not null && idle.Device == device)
        {
            timer.Change(Timeout.Infinite, Timeout.Infinite);
            var worker = idle;
            idle = null;
            return worker;
        }
        Clear();
        try { return new VoiceWorker(device); }
        catch (Exception e) when (device == VoiceDevice.GPU && (options.Device == VoiceDevice.Auto || options.Fallback) &&
            e is IOException or System.ComponentModel.Win32Exception)
        {
            FailedGpu();
            return new VoiceWorker(VoiceDevice.CPU);
        }
    }

    private static void Park(VoiceWorker worker)
    {
        Clear();
        idle = worker;
        expires = Environment.TickCount64 + Options.IdleSeconds * 1000L;
        timer.Change(3000, 3000);
    }

    internal static void Return(VoiceWorker worker, AssistantVoiceOptions options)
    {
        if (options.Warm && options == Options && !VoiceBenchmark.Busy) Park(worker);
        else worker.Dispose();
        if (Options.Device != VoiceDevice.Auto || calibrated || !VoiceBenchmark.Installed ||
            VoiceBenchmark.Cached is not null || VoiceBenchmark.Busy) return;
        calibrated = true;
        _ = UiCommand.RunAsync(CalibrateAsync, "STT benchmark");
    }

    private static async Task CalibrateAsync()
    {
        var result = await VoiceBenchmark.RunAsync();
        if (Options.Device == VoiceDevice.Auto && result.Timings.GpuUs > 0) Prepare();
    }
}
