using System.Text;

namespace TerminalFixture;

internal static class Output
{
    private static string Sample(string token) => $"[{token}] 中文 e\u0301 \x1b[31mRED\x1b[0m";

    internal static void Fragmented(string token)
    {
        using var output = Console.OpenStandardOutput();
        foreach (byte value in Encoding.UTF8.GetBytes(Sample(token) + "\r\n"))
        {
            output.WriteByte(value);
            output.Flush();
        }
    }

    internal static void Overflow()
    {
        using var output = Console.OpenStandardOutput();
        var block = Encoding.ASCII.GetBytes(new string('O', 4096));
        for (int i = 0; i < 64; i++) output.Write(block);
        output.Write("\r\nOVERFLOW END 262144\r\n"u8);
        output.Flush();
    }

    internal static void Tick()
    {
        Console.WriteLine("TICK START stop-input=stop interval-ms=300");
        using var stop = new CancellationTokenSource();
        var reader = Task.Run(() =>
        {
            while (Console.ReadLine() is { } line && line != "stop") { }
            stop.Cancel();
        });
        long count = 0;
        while (!stop.IsCancellationRequested)
        {
            Console.WriteLine($"TICK {++count}");
            Thread.Sleep(300);
        }
        reader.GetAwaiter().GetResult();
        Console.WriteLine($"TICK STOP count={count}");
    }

    internal static void Preview(string token)
    {
        Console.Write("\x1b[?1049h\x1b[2J\x1b[H");
        Console.WriteLine($"\x1b[1;36mTerminalFixture\x1b[0m   session {token}");
        Console.WriteLine();
        Console.WriteLine($"  Grid         {Console.WindowWidth} columns  ×  {Console.WindowHeight} rows");
        Console.WriteLine($"  Encoding     {Console.OutputEncoding.WebName}");
        Console.WriteLine("  Unicode      Zażółć gęślą jaźń  ·  中文  ·  e\u0301");
        Console.WriteLine("  ANSI         \x1b[31mred    \x1b[32mgreen    \x1b[33myellow    \x1b[34mblue    \x1b[35mmagenta    \x1b[36mcyan\x1b[0m");
        Console.WriteLine();
        Console.WriteLine("\x1b[90m  Commands: size, key <text>, count <n>, tick, quit\x1b[0m");
        Console.WriteLine();
        Console.Write("\x1b[32mready\x1b[0m > ");
    }

    internal static void Burst(Guid nonce)
    {
        var chunk = new StringBuilder();
        for (int batch = 0; batch < 1000; batch++)
        {
            chunk.Clear();
            for (int row = 0; row < 12; row++)
                chunk.Append($"\e[32mprogress {batch:D4}\r\e[36mBURST {nonce:N} {batch:D4} {row:D2}\e[0m\r\n");
            Console.Write(chunk.ToString());
            Thread.Sleep(10);
        }
        Console.WriteLine($"DONE {nonce:N}");
    }

    internal static void Paint(int frame)
    {
        int background = frame % 2 == 0 ? 41 : 42;
        var text = new StringBuilder($"\x1b[3;1H\x1b[2K\x1b[{background}mPAINT {frame}    \x1b[0m\x1b[3;17H");
        // Two-cell red guard, green guard, then seven two-cell bits, least significant first.
        text.Append("\x1b[41m  \x1b[42m  ");
        for (int bit = 0; bit < 7; bit++)
            text.Append((frame & (1 << bit)) != 0 ? "\x1b[42m  " : "\x1b[41m  ");
        Console.Write(text.Append("\x1b[0m\x1b[5;1H\x1b[J").ToString());
    }

    internal static int SelfTest(string token)
    {
        string text = Sample(token);
        using var output = new MemoryStream();
        foreach (byte value in Encoding.UTF8.GetBytes(text)) output.WriteByte(value);
        if (Encoding.UTF8.GetString(output.ToArray()) != text || !text.Contains("\x1b[31m", StringComparison.Ordinal))
            return 3;
        Console.WriteLine($"SELFTEST PASS token={token} utf8-bytes={output.Length} fragmented=bytewise vt=red");
        return 0;
    }
}
