using System.Diagnostics;
using System.Text;
using AL.Session.Contracts;
using AL.Terminal;

internal static class RetentionChecks
{
    internal static void Run()
    {
        Boundary();
        var random = new Random(49151);
        using var reference = new TerminalScreen(100, 25);
        using var fragmented = new TerminalScreen(100, 25);
        using var process = Process.GetCurrentProcess();
        byte[] block = Block();
        for (int i = 0; i < 256; i++)
        {
            long start = fragmented.Offset;
            bool alternate = i % 2 == 1;
            var mode = alternate ? "\e[?1049h\e[?25l\e[?1h\e[?2004h"u8 : "\e[?1049l\e[?25h\e[?1l\e[?2004l"u8;
            reference.Feed(mode);
            foreach (byte value in mode) fragmented.Feed([value]);
            reference.Resize(100 + i % 4, 25 + i % 3);
            fragmented.Resize(100 + i % 4, 25 + i % 3);
            reference.Feed(block);
            for (int position = 0; position < block.Length;)
            {
                int n = Math.Min(block.Length - position, random.Next(1, 4097));
                fragmented.Feed(block.AsSpan(position, n));
                position += n;
            }
            byte[] marker = Encoding.UTF8.GetBytes($"END-{i:D3}");
            reference.Feed(marker);
            fragmented.Feed(marker);
            var expected = reference.Snapshot(-1);
            var actual = fragmented.Snapshot(start);
            Require(actual is { Gap: true, Changes: [], History.Length: <= 100 } &&
                    actual.Offset == start + mode.Length + 1 + block.Length + marker.Length &&
                    actual.Alternate == alternate && actual.CursorVisible != alternate &&
                    actual.ApplicationCursor == alternate && actual.BracketedPaste == alternate &&
                    actual.Runs.Any(r => r.Text.Contains($"END-{i:D3}", StringComparison.Ordinal)),
                    $"state {i} offset {actual.Offset}");
            Compare(expected, actual, i);
            if ((i + 1) % 16 == 0)
            {
                process.Refresh();
                Console.WriteLine($"sample {i+1} {actual.Offset} {process.PrivateMemorySize64} {GC.GetTotalMemory(false)} {process.HandleCount}");
            }
        }
        Console.WriteLine("PASS 256 main/alternate comparisons, 64 MiB per parser plus mode and end markers");
    }

    private static void Compare(TerminalFrame a, TerminalFrame b, int cycle)
    {
        var normalized = b with { Gap = a.Gap, Runs = a.Runs, Changes = a.Changes, History = a.History };
        Require(a == normalized && a.History.SequenceEqual(b.History) && a.Runs.Length == b.Runs.Length,
                $"frame {cycle} offset {b.Offset}");
        for (int i = 0; i < a.Runs.Length; i++)
        {
            var left = a.Runs[i];
            var right = b.Runs[i];
            Require(left == right with { CellWidths = left.CellWidths } &&
                    (left.CellWidths ?? []).SequenceEqual(right.CellWidths ?? []),
                    $"run {i} cycle {cycle} offset {b.Offset}");
        }
    }

    private static byte[] Block()
    {
        var line = "\e[32mZażółć 界 e\u0301\e[0m";
        var padded = line + new string('.', 62 - Encoding.UTF8.GetByteCount(line)) + "\r\n";
        var block = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(padded, 4096)));
        Require(block.Length == 262144, "block");
        return block;
    }

    private static void Boundary()
    {
        using var terminal = new TerminalScreen(80, 25);
        terminal.Feed("x"u8);
        var tail = new byte[65535];
        Array.Fill(tail, (byte)'y');
        terminal.Feed(tail);
        var exact = terminal.Snapshot(0);
        Require(exact is { Gap: false, Changes.Length: 2 } && exact.Offset == 65536, "exact");
        exact.Changes![1].Bytes[0] = 0;
        terminal.Feed("z"u8);
        Require(terminal.Snapshot(0) is { Gap: true, Changes: [] }, "one byte over");
        var retained = terminal.Snapshot(1);
        Require(retained is { Gap: false, Changes.Length: 2 } &&
                retained.Changes[0].Bytes.SequenceEqual(tail) && retained.Changes[1].Bytes.AsSpan().SequenceEqual("z"u8),
                "earliest or alias");
        Console.WriteLine("PASS 65536 exact, 65537 gap, resumed at offset 1, independent bytes");
    }

    private static void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException(step);
    }
}
