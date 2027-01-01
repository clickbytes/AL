using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One UI-thread sampling round at a time. Closing cancels the outstanding host request.</summary>
internal sealed class TabCpuClock : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private DispatcherTimer? timer;
    private bool running;
    private bool stopped;

    internal void Start(Func<CancellationToken, Task> sample)
    {
        if (stopped || timer is not null) return;
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await TickAsync(sample);
        timer.Start();
    }

    internal async Task TickAsync(Func<CancellationToken, Task> sample)
    {
        if (stopped || running) return;
        running = true;
        try { await sample(lifetime.Token); }
        finally { running = false; }
    }

    public void Dispose()
    {
        if (stopped) return;
        stopped = true;
        timer?.Stop();
        timer = null;
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
