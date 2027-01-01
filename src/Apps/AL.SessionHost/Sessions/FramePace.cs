using System.Diagnostics;

namespace AL.SessionHost;

/// <summary>
/// How long a new frame waits for more output before it is sent. After a calm moment the wait is short, so that a key
/// press is answered at once. During steady output frames keep a distance, because each one costs a whole screen.
/// </summary>
internal sealed class FramePace
{
    /// <summary>Joins the echo of a command with the first output of its program.</summary>
    internal static readonly TimeSpan Collect = TimeSpan.FromMilliseconds(4);
    internal static readonly TimeSpan Distance = TimeSpan.FromMilliseconds(16);

    private long sent = Stopwatch.GetTimestamp() - Stopwatch.Frequency;

    internal TimeSpan Wait(long now)
    {
        var remaining = Distance - Stopwatch.GetElapsedTime(Interlocked.Read(ref sent), now);
        return remaining > Collect ? remaining : Collect;
    }

    internal void Sent(long now) => Interlocked.Exchange(ref sent, now);
}
