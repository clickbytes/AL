using System.Diagnostics;

namespace AL.Desktop;

internal readonly record struct ProcessSnapshot(double Seconds, long WorkingSet, long Managed, long Private, int Handles, int Threads);

// Samples this process: a snapshot before and after the run (with a full collection, to expose leaks) and
// a light sample every second in between (for the memory trend).
internal sealed class AppProcessSampler
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<ProcessSnapshot> samples = [];
    private CancellationTokenSource? stop;
    private Task? loop;

    internal ProcessSnapshot Take(bool collect)
    {
        if (collect)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        using var process = Process.GetCurrentProcess();
        return new(clock.Elapsed.TotalSeconds, process.WorkingSet64, GC.GetTotalMemory(false),
            process.PrivateMemorySize64, process.HandleCount, process.Threads.Count);
    }

    internal void Start()
    {
        if (loop is not null) return;
        stop = new CancellationTokenSource();
        var token = stop.Token;
        loop = Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var sample = Take(false);
                    lock (samples) samples.Add(sample);
                    await Task.Delay(1000, token);
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    internal async Task<IReadOnlyList<ProcessSnapshot>> StopAsync()
    {
        stop?.Cancel();
        if (loop is not null) await loop;
        stop?.Dispose();
        stop = null;
        loop = null;
        lock (samples) return samples.ToArray();
    }
}
