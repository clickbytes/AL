using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One idle worker pool and device benchmark per service set, created only when speech is used.</summary>
internal sealed class VoiceServices(IVoiceSettings settings) : IDisposable
{
    private VoiceRuntime? runtime;
    private bool disposed;
    private VoiceBenchmark? benchmark;
    internal VoiceBenchmark Benchmark => benchmark ??= new();
    internal VoiceRuntime Runtime
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return runtime ??= new(settings, Benchmark, () => Environment.TickCount64,
                VoiceHardware.Read, launch => new VoiceWorker(launch), update => Dispatcher.UIThread.Post(update));
        }
    }

    internal void Clear() => runtime?.Clear();

    // Ask AL can stay connected while standalone and inline STT are disabled.
    // In that case the assistant service does not reset the shared speech pool.
    internal void Stop()
    {
        benchmark?.Stop();
        Clear();
    }

    public void Dispose()
    {
        disposed = true;
        benchmark?.Stop();
        runtime?.Dispose();
        runtime = null;
    }
}
