using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AL.LiveIpcProbe;

internal static partial class ProbeTui
{
    [LibraryImport("kernel32")]
    private static partial nint GetStdHandle(int which);

    [LibraryImport("kernel32", SetLastError = true)]
    private static unsafe partial int GetConsoleScreenBufferInfo(nint output, short* info);

    private static unsafe (int Width, int Height) Window()
    {
        // COORD size, COORD cursor, WORD attributes, SMALL_RECT window, COORD maximum.
        short* info = stackalloc short[11];
        if (GetConsoleScreenBufferInfo(GetStdHandle(-11), info) == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        return (1 + info[7] - info[5], 1 + info[8] - info[6]);
    }

    internal static int Run()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        var previous = Window();
        Console.WriteLine($"LIVE-READY:{Environment.ProcessId}:{previous.Width}x{previous.Height}:GO");
        int seq = 0;
        while (Console.ReadKey(intercept: true).KeyChar == 'k')
        {
            var timer = Stopwatch.StartNew();
            var size = Window();
            // The probe always changes both axes. It never tells this process the target.
            while (size.Width == previous.Width || size.Height == previous.Height)
            {
                if (timer.ElapsedMilliseconds >= 1000) return 3;
                Thread.Sleep(1);
                size = Window();
            }
            Console.WriteLine($"LIVE-SEEN:{++seq}:{size.Width}x{size.Height}:OK");
            previous = size;
        }
        return 2;
    }
}
