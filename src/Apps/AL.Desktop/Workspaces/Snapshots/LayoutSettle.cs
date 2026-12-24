using System.Diagnostics;

namespace AL.Desktop;

// No event reports the end of a layout change, so a closing window looks again shortly.
// The limit keeps a change that does not end from holding the window open.
internal static class LayoutSettle
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    internal static async Task WaitAsync(Func<bool> changing)
    {
        var started = Stopwatch.GetTimestamp();
        while (changing() && Stopwatch.GetElapsedTime(started) < Limit) await Task.Delay(50);
    }
}
