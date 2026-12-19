using System.Text;

namespace AL.PtyProbe;

internal static class Tui
{
    internal static int Run()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        using var interrupted = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            if (e.SpecialKey == ConsoleSpecialKey.ControlC) interrupted.Set();
        };

        Console.Write("\x1b[?1049h\x1b[2J\x1b[H");
        try
        {
            Draw("READY");
            var value = ReadInput();
            Draw($"REPLY-{value}");
            if (ReadInput() != "size") return 2;
            Draw("RESIZED");
            if (!interrupted.Wait(12000)) return 3;
            Draw("INTERRUPTED");
            if (ReadInput() != "quit") return 4;
            Draw("BYE");
            return ReadInput() == "confirm" ? 0 : 5;
        }
        finally { Console.Write("\x1b[?1049l"); }
    }

    private static string ReadInput()
    {
        var text = new StringBuilder();
        while (text.Length < 64)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) return text.ToString();
            text.Append(key.KeyChar);
        }
        throw new InvalidDataException("Input too long");
    }

    private static void Draw(string value)
    {
        Console.Write($"\x1b[2;3H\x1b[2K\x1b[36mTUI-{value}-{Console.WindowWidth}x{Console.WindowHeight}\x1b[0m\r\n");
    }
}
