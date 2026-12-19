using System.Text;

internal static class TerminalProviderFixture
{
    internal static int Run()
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("EXTERNAL PROVIDER READY");
        while (Console.ReadLine() is { } line)
        {
            switch (line)
            {
                case "ping":
                    Console.WriteLine("PROVIDER PONG");
                    break;
                case "unicode":
                    Console.WriteLine("PROVIDER ZAŻÓŁĆ");
                    break;
                case "size":
                    Console.WriteLine(FormattableString.Invariant($"PROVIDER SIZE {Console.WindowWidth}x{Console.WindowHeight}"));
                    break;
                case "exit":
                    return 17;
                default:
                    Console.WriteLine("PROVIDER UNKNOWN INPUT");
                    break;
            }
        }
        return 0;
    }
}
