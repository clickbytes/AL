using System.Collections.Concurrent;

namespace AL.SessionHost;

internal readonly record struct ExtensionWorkerScope(Guid Id, bool PerSession);

internal sealed class ExtensionRestartBackoff(TimeProvider clock)
{
    private static readonly TimeSpan StableRun = TimeSpan.FromSeconds(30);
    private const int MinimumDelayMilliseconds = 250, MaximumFailures = 4;
    private readonly ConcurrentDictionary<ExtensionWorkerScope, Failure> failures = new();

    private readonly record struct Failure(int Count, long RecordedAt);

    internal bool IsBlocked(ExtensionWorkerScope scope) => failures.TryGetValue(scope, out var failure) &&
        clock.GetElapsedTime(failure.RecordedAt) < TimeSpan.FromMilliseconds(MinimumDelayMilliseconds << (failure.Count - 1));

    internal void RecordFailure(ExtensionWorkerScope scope, long activatedAt, long detectedAt)
    {
        var now = clock.GetTimestamp();
        if (clock.GetElapsedTime(activatedAt, detectedAt) >= StableRun)
        {
            failures[scope] = new Failure(1, now);
            return;
        }
        failures.AddOrUpdate(scope, new Failure(1, now),
            (_, previous) => new Failure(Math.Min(MaximumFailures, previous.Count + 1), now));
    }

    internal void Clear(ExtensionWorkerScope scope) => failures.TryRemove(scope, out _);
}
