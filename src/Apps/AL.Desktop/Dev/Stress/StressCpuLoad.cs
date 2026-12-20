using System.Diagnostics;
namespace AL.Desktop;

// CPU load: busy slices of about 10 ms steered by a running busy/elapsed ratio, so the timer granularity of
// Sleep does not change the average. Total demand is percent x logical processors / 100 cores.
internal static class StressCpuLoad
{
    private static int workers;

    // Worker threads still running; zero once Run returned.
    internal static int ActiveWorkers => Volatile.Read(ref workers);

    internal static (int Threads, double Duty) Plan(int percent, int logicalProcessors)
    {
        var demand = percent * logicalProcessors / 100.0;
        var threads = Math.Clamp((int)Math.Ceiling(demand), 1, logicalProcessors);
        return (threads, Math.Min(1.0, demand / threads));
    }

    internal static void Run(StressSpec spec, StressStop stop)
    {
        var (threads, duty) = Plan(spec.Percent, Environment.ProcessorCount);
        var running = new List<Thread>(threads);
        for (var index = 0; index < threads; index++)
        {
            Interlocked.Increment(ref workers);
            var thread = new Thread(() =>
            {
                try { Work(duty, stop); }
                finally { Interlocked.Decrement(ref workers); }
            }) { IsBackground = true, Name = "dev-stress-cpu" };
            thread.Start();
            running.Add(thread);
        }
        stop.WaitUntilRequested();
        foreach (var thread in running) thread.Join();
    }

    private static void Work(double duty, StressStop stop)
    {
        var clock = Stopwatch.StartNew();
        double busyMs = 0;
        while (!stop.Requested)
        {
            if (busyMs < duty * clock.Elapsed.TotalMilliseconds)
            {
                var slice = clock.Elapsed;
                while (!stop.Requested && (clock.Elapsed - slice).TotalMilliseconds < 10) Thread.SpinWait(200);
                busyMs += (clock.Elapsed - slice).TotalMilliseconds;
            }
            else Thread.Sleep(1);
        }
    }
}
