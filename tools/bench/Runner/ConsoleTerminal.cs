using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace AL.Bench;

/// <summary>
/// The plain console: the same cmd with the same arguments and prompt in a pseudo console of the ConPTY that AL ships,
/// without a job object. Its output is only read and searched, never parsed into a screen.
/// </summary>
internal sealed partial class ConsoleTerminal : IShellTerminal
{
    // What a terminal is asked when ConPTY starts: the device attributes and the position of the cursor.
    private const string Attributes = "\e[c", Position = "\e[6n";
    private readonly PseudoConsole console;
    private readonly Channel<string> markers = Channel.CreateUnbounded<string>();
    private readonly Lock input = new();
    private readonly Task reading;
    // The end of the output, kept for the report of a failed command.
    private readonly byte[] recent = new byte[8192];
    private int recentLength;

    private ConsoleTerminal(PseudoConsole console)
    {
        this.console = console;
        reading = Task.Factory.StartNew(Read, CancellationToken.None, TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    internal static ConsoleTerminal Open(string folder)
    {
        var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        // As CmdAdapter starts it in AL: without AutoRun, and with the prompt marks and the folder report.
        var prompt = Environment.GetEnvironmentVariable("PROMPT") is { Length: > 0 } own ? own : "$P$G";
        var variables = new Dictionary<string, string>
        {
            ["PROMPT"] = @"$E]133;D$E\$E]133;A$E\$E]9;9;$P$E\" + prompt
        };
        return new(PseudoConsole.Start(shell, $"\"{shell}\" /d /q", folder, variables, Measurement.Columns,
            Measurement.Rows));
    }

    public Task SendAsync(string text, CancellationToken ct)
    {
        Send(text);
        return Task.CompletedTask;
    }

    public async Task<string> WaitForAsync(string[] wanted, CancellationToken ct)
    {
        while (true)
        {
            var found = await markers.Reader.ReadAsync(ct);
            if (wanted.Contains(found)) return found;
        }
    }

    public Task<string> RecentAsync(CancellationToken ct)
    {
        lock (recent)
            return Task.FromResult(Sequences().Replace(Encoding.UTF8.GetString(recent, 0, recentLength), ""));
    }

    public async ValueTask DisposeAsync()
    {
        console.Close();
        await reading;
        console.Dispose();
    }

    private void Send(string text)
    {
        lock (input)
        {
            console.Input.Write(Encoding.UTF8.GetBytes(text));
            console.Input.Flush();
        }
    }

    private void Read()
    {
        var scanner = new StreamScanner(Attributes, Position, Measurement.Ready, Measurement.Succeeded,
            Measurement.Failed);
        try
        {
            while (console.Output.Read(scanner.Space.Span) is var read and > 0)
            {
                Keep(scanner.Space.Span[..read]);
                foreach (var word in scanner.Take(read))
                    if (word == Attributes) Send("\e[?1;2c");
                    else if (word == Position) Send("\e[1;1R");
                    else markers.Writer.TryWrite(word);
            }
            markers.Writer.TryComplete(new EndOfStreamException("The plain console ended."));
        }
        catch (IOException failure)
        {
            markers.Writer.TryComplete(failure);
        }
    }

    private void Keep(ReadOnlySpan<byte> data)
    {
        lock (recent)
        {
            if (data.Length > recent.Length) data = data[^recent.Length..];
            var old = Math.Min(recentLength, recent.Length - data.Length);
            recent.AsSpan(recentLength - old, old).CopyTo(recent);
            data.CopyTo(recent.AsSpan(old));
            recentLength = old + data.Length;
        }
    }

    // Control sequences of a terminal: CSI, OSC and the short ones.
    [GeneratedRegex("\\e(\\[[0-?]*[ -/]*[@-~]|\\][^\\a\\e]*(\\a|\\e\\\\)|[@-_])")]
    private static partial Regex Sequences();
}
