using Avalonia.Threading;

namespace AL.Desktop;

// Desktop-dispatcher owned. Only idle processes are shared, never an active recording or its transcript.
internal sealed class VoiceRuntime : IDisposable
{
    private static VoiceRuntime? desktop;
    /// <summary>The one instance of the desktop, until its windows get it passed in.</summary>
    internal static VoiceRuntime Desktop => desktop ??= new(AssistantService.Shared, VoiceBenchmark.Desktop,
        () => Environment.TickCount64, VoiceHardware.Read, launch => new VoiceWorker(launch),
        update => Dispatcher.UIThread.Post(update));

    private readonly IVoiceSettings settings;
    private readonly IVoiceBenchmark benchmark;
    private readonly Func<long> clock;
    private readonly Func<VoiceAdapter?> hardware;
    private readonly Func<VoiceLaunch, IVoiceWorker> start;
    private readonly Timer timer;
    private IVoiceWorker? idle;
    private long expires, gpuRetryAt;
    private bool calibrated;
    // The device setting at the time of a failure of the GPU during a recording.
    private VoiceDevice? failedWith;

    /// <param name="post">Runs the eviction of an idle worker on the thread that owns this instance.</param>
    internal VoiceRuntime(IVoiceSettings settings, IVoiceBenchmark benchmark, Func<long> clock,
        Func<VoiceAdapter?> hardware, Func<VoiceLaunch, IVoiceWorker> start, Action<Action> post)
    {
        (this.settings, this.benchmark, this.clock, this.hardware, this.start) =
            (settings, benchmark, clock, hardware, start);
        timer = new(_ => post(CheckIdle));
        benchmark.Starting += Clear;
        benchmark.Measured += AllowGpu;
    }

    internal AssistantVoiceOptions Options => settings.Voice;
    internal string? LastBackend { get; set; }

    /// <summary>The GPU failed during a recording. Auto stays on the CPU until the device is changed, measured
    /// again or AL restarts.</summary>
    internal bool AutoOnCpu
    {
        get
        {
            ForgetAfterNewChoice();
            return failedWith is not null && Options.Device == VoiceDevice.Auto;
        }
    }

    internal void CheckIdle()
    {
        if (idle is null || idle.Exited || clock() >= expires ||
            idle.Device == VoiceDevice.GPU && hardware() is not { FreeMiB: >= VoiceDevices.ReserveMiB })
            Clear();
    }

    internal void Clear()
    {
        ForgetAfterNewChoice();
        timer.Change(Timeout.Infinite, Timeout.Infinite);
        var previous = idle;
        idle = null;
        previous?.Dispose();
    }

    // A new choice of device tries the GPU again. AL clears the runtime after it saved one.
    private void ForgetAfterNewChoice()
    {
        if (failedWith != Options.Device) failedWith = null;
    }

    internal void AllowGpu() => (gpuRetryAt, failedWith) = (0, null);
    /// <summary>The GPU could not start. It gets another chance after a minute.</summary>
    internal void FailedStart() => gpuRetryAt = clock() + 60_000;
    internal void FailedRecording() => failedWith = Options.Device;

    internal void Prepare()
    {
        if (!Options.Warm || benchmark.Busy || idle is not null) return;
        try { Park(Take(Options)); }
        catch (Exception e) when (AssistantOptions.Expected(e)) { }
    }

    internal IVoiceWorker Take(AssistantVoiceOptions options)
    {
        var gpu = options.Device != VoiceDevice.CPU && benchmark.Installed;
        var adapter = gpu ? hardware() : null;
        if (idle is not null && (idle.Exited || clock() >= expires)) Clear();
        var failed = clock() < gpuRetryAt || options.Device == VoiceDevice.Auto && AutoOnCpu;
        var device = VoiceDevices.Select(options, gpu ? benchmark.Cached : null, adapter,
            gpu, idle?.Device == VoiceDevice.GPU, failed);
        if (idle is not null && idle.Device == device)
        {
            timer.Change(Timeout.Infinite, Timeout.Infinite);
            var worker = idle;
            idle = null;
            return worker;
        }
        Clear();
        var fallback = device == VoiceDevice.GPU && VoiceDevices.MayUseCpu(options);
        try { return start(new(device, CpuFallback: fallback)); }
        catch (Exception e) when (fallback && e is IOException or System.ComponentModel.Win32Exception)
        {
            FailedStart();
            return start(new(VoiceDevice.CPU));
        }
    }

    /// <summary>A CPU worker that recognizes kept audio. It is never shared.</summary>
    internal IVoiceWorker Replay() => start(new(VoiceDevice.CPU, Replay: true));

    /// <summary>A worker after a complete recording.</summary>
    internal void Return(IVoiceWorker worker, AssistantVoiceOptions options)
    {
        if (options.Warm && options == Options && !benchmark.Busy) Park(worker);
        else worker.Dispose();
        if (Options.Device != VoiceDevice.Auto || calibrated || !benchmark.Installed ||
            benchmark.Cached is not null || benchmark.Busy) return;
        calibrated = true;
        _ = UiCommand.RunAsync(CalibrateAsync, "STT benchmark");
    }

    /// <summary>A worker that is still loading. It goes on, so that the next press finds it ready, also when no
    /// model is kept between recordings.</summary>
    internal void Keep(IVoiceWorker worker, AssistantVoiceOptions options)
    {
        if (options == Options && !benchmark.Busy) Park(worker);
        else worker.Dispose();
    }

    private void Park(IVoiceWorker worker)
    {
        Clear();
        idle = worker;
        expires = clock() + Options.IdleSeconds * 1000L;
        timer.Change(3000, 3000);
    }

    private async Task CalibrateAsync()
    {
        var result = await benchmark.RunAsync();
        if (Options.Device == VoiceDevice.Auto && result.Timings.GpuUs > 0) Prepare();
    }

    public void Dispose()
    {
        benchmark.Starting -= Clear;
        benchmark.Measured -= AllowGpu;
        Clear();
        timer.Dispose();
    }
}
