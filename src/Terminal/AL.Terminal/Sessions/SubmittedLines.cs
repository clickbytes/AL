using System.Diagnostics;

namespace AL.Terminal;

/// <summary>
/// Whether a prompt was drawn after the last line that was sent to the shell. Until then the shell may be running that
/// line, also inside its own process, where no child process shows it.
/// </summary>
internal sealed class SubmittedLines
{
    // A line that was typed ahead is echoed just after the next prompt. The prompt counts once it has stayed this long.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);
    private int matched;
    private long drawn, submitted, drawnAt;

    /// <summary>Counts the prompt marks (OSC 133;A) of the output, which can be split between reads.</summary>
    internal void Follow(ReadOnlySpan<byte> output)
    {
        var mark = "\u001b]133;A"u8;
        foreach (var value in output)
        {
            matched = value == mark[matched] ? matched + 1 : value == mark[0] ? 1 : 0;
            if (matched < mark.Length) continue;
            matched = 0;
            drawn++;
            drawnAt = Stopwatch.GetTimestamp();
        }
    }

    internal void Send(string input)
    {
        if (EndsLine(input)) submitted = drawn;
    }

    internal bool Answered => drawn > submitted && Stopwatch.GetElapsedTime(drawnAt) >= Settle;

    // Enter as a byte, Ctrl+O of bash, the keypad, and Enter as a key with modifiers (Windows and kitty forms).
    private static bool EndsLine(string input) => input.AsSpan().IndexOfAny('\r', '\n', '\u000f') >= 0 ||
        input.Contains("\u001bOM", StringComparison.Ordinal) ||
        input.Contains("\u001b[13;", StringComparison.Ordinal) ||
        input.Contains("\u001b[13u", StringComparison.Ordinal);
}
