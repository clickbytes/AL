using System.Diagnostics;

namespace TerminalFixture;

internal sealed class Workload : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private Task? worker;

    // Fixed single-worker comparison. A second 'load' cannot stack or extend the run.
    internal void Start() => worker ??= Task.Factory.StartNew(() =>
    {
        long start = Stopwatch.GetTimestamp();
        while (!stop.IsCancellationRequested && Stopwatch.GetElapsedTime(start).TotalSeconds < 45)
            Thread.SpinWait(25000);
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public void Dispose()
    {
        stop.Cancel();
        worker?.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
