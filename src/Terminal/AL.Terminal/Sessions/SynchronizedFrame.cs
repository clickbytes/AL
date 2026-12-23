using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Terminal;

/// <summary>
/// The last complete frame before a synchronized update (DECSET 2026), kept for a limited time so that readers do not
/// see half of the update.
/// </summary>
internal sealed class SynchronizedFrame(TimeSpan limit)
{
    private static ReadOnlySpan<byte> Begin => "\e[?2026h"u8;
    private static ReadOnlySpan<byte> End => "\e[?2026l"u8;
    private byte[] tail = [];
    private TerminalFrame? held;
    private long since;

    internal TerminalFrame? Current => held is not null && Stopwatch.GetElapsedTime(since) < limit ? held : null;
    internal TimeSpan? Remaining
    {
        get
        {
            // One reading of the clock, so that the result cannot become negative between two.
            var remaining = limit - Stopwatch.GetElapsedTime(since);
            return held is not null && remaining > TimeSpan.Zero ? remaining : null;
        }
    }


    /// <summary>
    /// Where the output must be split so that the screen before the split is complete: the last byte of the last
    /// opening that this output does not close again, or -1. The sequence may have started in an earlier read.
    /// </summary>
    internal int FindOpening(ReadOnlySpan<byte> bytes)
    {
        byte[] joined = [.. tail, .. bytes];
        int before = tail.Length;
        tail = joined[^Math.Min(Begin.Length - 1, joined.Length)..];
        int start = joined.AsSpan().LastIndexOf(Begin);
        return start < 0 || joined.AsSpan(start).IndexOf(End) >= 0 ? -1 : start + Begin.Length - 1 - before;
    }

    internal void Hold(TerminalFrame frame)
    {
        held = frame;
        since = Stopwatch.GetTimestamp();
    }

    internal void Release() => held = null;
}
