using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One idle worker pool and device benchmark per service set, created only when speech is used.</summary>
internal sealed class VoiceServices(IVoiceSettings settings) : IDisposable
{
    private VoiceRuntime? runtime;
    private bool disposed;
    internal VoiceBenchmark Benchmark => field ??= new();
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

    public void Dispose()
    {
        disposed = true;
        runtime?.Dispose();
        runtime = null;
    }
}
