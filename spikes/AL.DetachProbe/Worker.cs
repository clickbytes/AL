using System.Diagnostics;
using System.Text;

namespace AL.PtyProbe;

internal static class Worker
{
    internal static int Run()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        if (!ControlledScript.AwaitRelease()) return 4;
        long tick = 0;
        int ack = 0;
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 1900)
        {
            if (timer.ElapsedMilliseconds >= tick * 125)
                Console.WriteLine($"DETACH-TICK:{++tick:D8}:READY");
            if (Console.KeyAvailable)
            {
                char key = Console.ReadKey(intercept: true).KeyChar;
                if (!char.IsAsciiLetter(key)) return 3;
                Console.WriteLine($"DETACH-ACK:{++ack}:{key}:DONE");
            }
            Thread.Sleep(20);
        }
        return 2;
    }
}
