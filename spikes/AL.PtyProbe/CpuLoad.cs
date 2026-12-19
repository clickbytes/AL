using System.Diagnostics;

namespace AL.PtyProbe;

internal static class CpuLoad
{
    internal const int WorkerCount = 4;
    private static long completed;
    private static long checksum;

    private static void Compute()
    {
        // Count completed batches rather than loop iterations on the reporting thread.
        ulong value = (ulong)Environment.CurrentManagedThreadId;
        while (true)
        {
            for (int i = 0; i < 65536; i++)
                value = unchecked(value * 6364136223846793005UL + 1);
            Volatile.Write(ref checksum, unchecked((long)value));
            Interlocked.Increment(ref completed);
        }
    }

    internal static void Run(Action? onMemoryRequest = null)
    {
        for (int i = 0; i < WorkerCount; i++)
            new Thread(Compute) { IsBackground = true }.Start();

        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true).KeyChar;
                if (key == 'm' && onMemoryRequest != null)
                {
                    onMemoryRequest();
                    onMemoryRequest = null;
                }
                if (key is >= 'a' and <= 'f') Console.WriteLine($"AL-ACK-{key}");
            }
            if (clock.ElapsedMilliseconds >= 100)
            {
                Console.WriteLine($"AL-COUNT:{Interlocked.Read(ref completed)}:");
                clock.Restart();
            }
            Thread.Sleep(10);
        }
    }
}
