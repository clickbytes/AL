using static TerminalHelpers;

/// <summary>What the external terminal of the extension check starts: this program, which echoes each line.</summary>
internal static class FixtureTerminal
{
    internal static bool Requested(string[] args) =>
        File.Exists("extension-terminal-fixture-mode") || args.FirstOrDefault() == "--al-terminal-session";

    internal static int Serve(string[] args)
    {
        Check(args is ["--al-terminal-session", "fixture.terminal"] && File.Exists("extension-terminal-fixture-mode"),
            "external terminal launch argv and working directory");
        Console.WriteLine("EXT-TERMINAL-FIXTURE-READY");
        while (Console.ReadLine() is { } line)
            Console.WriteLine($"EXT-TERMINAL-ACK {line}");
        return 0;
    }
}
