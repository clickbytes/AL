namespace AL.Terminal;

/// <summary>
/// Whether a prompt was drawn after the last line that was sent to the shell. Until then the shell may be running that
/// line, also inside its own process, where no child process shows it.
/// </summary>
internal sealed class SubmittedLines(TimeProvider? time = null)
{
    // A prompt counts once it has stayed this long, because the shell may draw more after it.
    internal static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);
    // Fewer prompts than lines: the shell may still have to read a line that was typed ahead, which takes it long on a
    // busy computer, or a program has read that line. Nothing tells which, so the prompt has to stay much longer.
    internal static readonly TimeSpan SettleTypedAhead = TimeSpan.FromSeconds(5);
    private readonly TimeProvider time = time ?? TimeProvider.System;
    private int matched;
    // Lines that were sent and that no prompt has followed yet.
    private int open;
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
            if (open > 0) open--;
            drawnAt = time.GetTimestamp();
        }
    }

    internal void Send(string input)
    {
        var ends = LineEnds(input);
        if (ends == 0) return;
        // Programs have read the lines before.
        if (Answered) open = 0;
        open += ends;
        submitted = drawn;
    }

    internal bool Answered => drawn > submitted &&
        time.GetElapsedTime(drawnAt) >= (open > 0 ? SettleTypedAhead : Settle);

    // Enter as a byte, Ctrl+O of bash, the keypad, and Enter as a key with modifiers (Windows and kitty forms).
    private static int LineEnds(string input)
    {
        var text = input.AsSpan();
        return text.Count('\r') + text.Count('\n') - text.Count("\r\n") + text.Count('\u000f') +
            text.Count("\u001bOM") + text.Count("\u001b[13u") +
            // The Windows form comes twice, for the press and the release.
            (input.Contains("\u001b[13;", StringComparison.Ordinal) ? 1 : 0);
    }
}
