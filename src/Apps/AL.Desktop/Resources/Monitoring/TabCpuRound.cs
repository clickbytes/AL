using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class TabCpuRound<TTarget>
{
    internal TimeSpan Budget { get; } = TimeSpan.FromMilliseconds(850);
    internal const int MaximumReads = 8;
    private int startIndex;

    internal async Task<int> RunAsync(IReadOnlyList<TTarget> targets,
        Func<TTarget, CancellationToken, Task> read, Func<long> timestamp, CancellationToken cancellationToken)
    {
        if (targets.Count == 0) return 0;
        var started = timestamp();
        var count = 0;
        var limit = Math.Min(targets.Count, MaximumReads);
        while (count < limit && !cancellationToken.IsCancellationRequested &&
            Stopwatch.GetElapsedTime(started, timestamp()) < Budget)
        {
            var index = startIndex % targets.Count;
            Task pending;
            if (cancellationToken.IsCancellationRequested) break;
            try { pending = read(targets[index], cancellationToken); }
            catch (Exception error) when (ExpectedReadFailure(error)) { break; }

            startIndex = (index + 1) % targets.Count;
            count++;
            try
            {
                await pending;
            }
            catch (Exception error) when (ExpectedReadFailure(error))
            {
            }
        }
        return count;
    }

    internal static bool Matches(TabCpuTarget target, Guid generation, SessionInfo? current) =>
        generation == target.Generation && current is { Exited: false } live &&
        live.Id == target.Session && live.StartedUtcTicks == target.StartedUtcTicks;

    private static bool ExpectedReadFailure(Exception error) => error is InvalidOperationException or
        OperationCanceledException or IOException or TimeoutException or System.ComponentModel.Win32Exception or
        UnauthorizedAccessException;
}
