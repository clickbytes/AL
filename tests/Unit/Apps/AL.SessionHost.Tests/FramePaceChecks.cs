using System.Diagnostics;
using AL.SessionHost;

namespace AL.SessionHost.Tests;

internal static class FramePaceChecks
{
    internal static async Task RunAsync()
    {
        CheckPace();
        await CheckDelayAsync();
    }

    private static void CheckPace()
    {
        long At(double milliseconds) => (long)((1000 + milliseconds) * Stopwatch.Frequency / 1000);
        var pace = new FramePace();
        Require(pace.Wait(Stopwatch.GetTimestamp()) == FramePace.Collect, "the first frame waits only for its output");
        pace.Sent(At(0));
        Require(Math.Abs((pace.Wait(At(1)) - TimeSpan.FromMilliseconds(15)).TotalMilliseconds) < 0.1,
            "steady output keeps the distance of two frames");
        Require(pace.Wait(At(13)) == FramePace.Collect, "the rest of the distance is never shorter than the wait for output");
        Require(pace.Wait(At(500)) == FramePace.Collect, "a key press after a calm moment is answered at once");
        Console.WriteLine("PASS pace of frames: first, steady, almost over and calm");
    }

    private static async Task CheckDelayAsync()
    {
        // This measures speed. The best of several waits, because a busy computer may hold up any single one, against
        // the best of as many waits of the ordinary timer, which the same computer slows alike.
        var best = TimeSpan.MaxValue;
        var ordinary = TimeSpan.MaxValue;
        for (int i = 0; i < 50; i++)
        {
            long start = Stopwatch.GetTimestamp();
            await PreciseDelay.WaitAsync(FramePace.Collect, CancellationToken.None);
            var taken = Stopwatch.GetElapsedTime(start);
            Require(taken > TimeSpan.FromMilliseconds(3), $"a wait of 4 ms ended after {taken.TotalMilliseconds:0.0} ms");
            if (taken < best) best = taken;
            start = Stopwatch.GetTimestamp();
            await Task.Delay(FramePace.Collect);
            taken = Stopwatch.GetElapsedTime(start);
            if (taken < ordinary) ordinary = taken;
        }
        // Clearly quicker than the ordinary timer, or, where that timer is precise too, near the time asked for.
        Require(best < ordinary * 0.75 || best < FramePace.Collect * 2,
            $"the shortest wait of 4 ms took {best.TotalMilliseconds:0.0} ms, of the ordinary timer " +
            $"{ordinary.TotalMilliseconds:0.0} ms");

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        try
        {
            await PreciseDelay.WaitAsync(CheckLimits.Hang, cancel.Token);
            throw new InvalidOperationException("a cancelled wait went on");
        }
        catch (OperationCanceledException) { }
        Console.WriteLine($"PASS short waits: 4 ms take {best.TotalMilliseconds:0.0} ms at best, and a wait can be cancelled");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
