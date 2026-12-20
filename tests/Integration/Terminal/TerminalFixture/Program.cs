using System.Diagnostics;
using System.Text;
using TerminalFixture;

Console.OutputEncoding = Console.InputEncoding = new UTF8Encoding(false);
var cliProbe = args is ["cli-probe", ..];
if (!cliProbe && args is not ["A" or "B"]) return 2;
if (cliProbe)
{
    var argumentsMatch = args is ["cli-probe", "argument with spaces", "quote\"and\\", "", _];
    var directoryMatches = argumentsMatch &&
        string.Equals(Environment.CurrentDirectory, args[4], StringComparison.OrdinalIgnoreCase);
    var environmentMatches = Environment.GetEnvironmentVariable("AL_CLI_PROBE_PRIVATE") is null &&
        Environment.GetEnvironmentVariable("PATH") is null &&
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SystemRoot")) &&
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TEMP"));
    if (directoryMatches) File.WriteAllText("cli-fixture-started.txt", "started");
    Console.WriteLine($"CLI PROBE argv={argumentsMatch} cwd={directoryMatches} env={environmentMatches} cpu={JobRate.Current()}");
    if (!argumentsMatch || !directoryMatches || !environmentMatches) return 2;
}
var token = cliProbe ? "B" : args[0];
if (Environment.GetEnvironmentVariable("AL_FIXTURE_SELFTEST") == "1")
    return Output.SelfTest(token);

using var process = Process.GetCurrentProcess();
using var workload = new Workload();
long count = 0;
Console.WriteLine($"FIXTURE READY token={token} pid={process.Id} startUtc={process.StartTime.ToUniversalTime():O}");
Console.WriteLine("Commands: size alt alt-enter alt-leave key count flood overflow tick load paint quit");
while (Console.ReadLine() is { } line)
{
    switch (line)
    {
        case "quit":
            Console.WriteLine("EXIT clean");
            return 0;
        case "size":
            Console.WriteLine($"SIZE {Console.WindowWidth}x{Console.WindowHeight}");
            break;
        case "alt-enter":
            Console.Write("\x1b[?1049hALT SCREEN BEGIN");
            break;
        case "alt-leave":
            Console.Write("\x1b[?1049lALT SCREEN END\r\n");
            break;
        case "alt":
            Console.Write("\x1b[?1049hALT SCREEN — 中文 e\u0301\x1b[?1049l\r\nALT ACK\r\n");
            break;
        case "flood":
            Output.Fragmented(token);
            break;
        case "overflow":
            Output.Overflow();
            break;
        case "tick":
            Output.Tick();
            break;
        case "preview":
            Output.Preview(token);
            break;
        case "load":
            workload.Start();
            Console.WriteLine($"LOAD READY cpu={JobRate.Current()}");
            break;
        default:
            if (line.StartsWith("key ", StringComparison.Ordinal))
                Console.WriteLine("KEY ACK " + line[4..]);
            else if (line.StartsWith("burst ", StringComparison.Ordinal) &&
                Guid.TryParseExact(line.AsSpan(6), "N", out var nonce))
                Output.Burst(nonce);
            else if (line == "count" || line.StartsWith("count ", StringComparison.Ordinal))
            {
                int n = line.Length > 6 && int.TryParse(line.AsSpan(6), out int value)
                    ? Math.Clamp(value, 1, 100000) : 5;
                for (int i = 0; i < n; i++) Console.WriteLine($"COUNT {++count}");
            }
            else if (line.StartsWith("paint ", StringComparison.Ordinal) &&
                int.TryParse(line.AsSpan(6), out int frame) && frame is >= 0 and <= 1000)
                Output.Paint(frame);
            else Console.WriteLine("UNKNOWN");
            break;
    }
    Console.Out.Flush();
}
return 0;
