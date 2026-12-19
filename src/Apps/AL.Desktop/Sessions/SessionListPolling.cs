using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class SessionListPolling : IDisposable
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly Func<Task> refresh;
    private bool disposed;

    internal SessionListPolling(Func<Task> refresh)
    {
        this.refresh = refresh;
        timer.Tick += Tick;
    }

    internal void Start()
    {
        if (!disposed) timer.Start();
    }

    internal void Stop() => timer.Stop();

    private void Tick(object? sender, EventArgs args)
    {
        if (!disposed && timer.IsEnabled) _ = refresh();
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        timer.Tick -= Tick;
    }
}
