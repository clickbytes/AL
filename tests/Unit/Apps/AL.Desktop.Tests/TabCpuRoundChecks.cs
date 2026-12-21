using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;

internal static class TabCpuRoundChecks
{
    internal static void Run()
    {
        CheckScenarioSizes();
        CheckDuplicateViewsAndRotation();
        CheckInterruptedRoundAndCursor();
        CheckSlowReadStopsAtBudget();
        CheckOwnerAndSessionIdentity();
        CheckFreshness();
    }

    private static void CheckScenarioSizes()
    {
        foreach (var count in new[] { 1, 4, 8 })
        {
            var targets = Enumerable.Range(0, count)
                .Select(_ => new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 1)).ToArray();
            var reads = new List<TabCpuTarget>();
            var round = new TabCpuRound<TabCpuTarget>();
            var now = Stopwatch.Frequency;
            var started = round.RunAsync(targets, (target, _) =>
            {
                reads.Add(target);
                return Task.CompletedTask;
            }, () => now, CancellationToken.None).GetAwaiter().GetResult();
            if (started != count || reads.Count != count || reads.Distinct().Count() != count)
                throw new InvalidOperationException($"A round must sample each of {count} available sessions once.");
            Console.WriteLine($"PASS CPU round {count} sessions: {started} started reads");
        }
    }

    private static void CheckDuplicateViewsAndRotation()
    {
        var first = Target();
        var second = Target();
        var targets = new[] { first, first, second }.Distinct().ToArray();
        var round = new TabCpuRound<TabCpuTarget>();
        var reads = new List<TabCpuTarget>();
        using (var interrupted = new CancellationTokenSource())
        {
            round.RunAsync(targets, (target, _) =>
            {
                reads.Add(target);
                interrupted.Cancel();
                return Task.CompletedTask;
            }, Stopwatch.GetTimestamp, interrupted.Token).GetAwaiter().GetResult();
        }
        round.RunAsync(targets, (target, _) =>
        {
            reads.Add(target);
            return Task.CompletedTask;
        }, Stopwatch.GetTimestamp, CancellationToken.None).GetAwaiter().GetResult();
        if (!reads.SequenceEqual(new[] { first, second, first }))
            throw new InvalidOperationException("Duplicate views must share reads and rotation must continue after A to B to A.");
        Console.WriteLine("PASS CPU round duplicate views and A-B-A rotation");
    }

    private static void CheckInterruptedRoundAndCursor()
    {
        var targets = Enumerable.Range(0, 4).Select(_ => Target()).ToArray();
        var round = new TabCpuRound<TabCpuTarget>();
        var reads = new List<TabCpuTarget>();
        using (var alreadyCancelled = new CancellationTokenSource())
        {
            alreadyCancelled.Cancel();
            var notStarted = round.RunAsync(targets, (target, _) =>
            {
                reads.Add(target);
                return Task.CompletedTask;
            }, Stopwatch.GetTimestamp, alreadyCancelled.Token).GetAwaiter().GetResult();
            if (notStarted != 0) throw new InvalidOperationException("Cancellation before a read must not advance the round.");
        }
        using var interrupted = new CancellationTokenSource();
        var attempts = 0;
        var started = round.RunAsync(targets, (target, _) =>
        {
            reads.Add(target);
            if (++attempts == 2) interrupted.Cancel();
            return Task.CompletedTask;
        }, Stopwatch.GetTimestamp, interrupted.Token).GetAwaiter().GetResult();
        round.RunAsync(targets, (target, _) =>
        {
            reads.Add(target);
            return Task.CompletedTask;
        }, Stopwatch.GetTimestamp, CancellationToken.None).GetAwaiter().GetResult();
        if (started != 2 || reads.Take(4).Distinct().Count() != 4 ||
            reads[0] != targets[0] || reads[1] != targets[1] ||
            reads[2] != targets[2] || reads[3] != targets[3])
            throw new InvalidOperationException("An interrupted batch must preserve the next unread target.");

        var failures = 0;
        var failureRound = new TabCpuRound<TabCpuTarget>();
        var failureCount = failureRound.RunAsync(targets, (target, _) =>
        {
            if (target == targets[0]) return Task.FromException(new IOException("fixture read failure"));
            failures++;
            return Task.CompletedTask;
        }, Stopwatch.GetTimestamp, CancellationToken.None).GetAwaiter().GetResult();
        if (failureCount != 4 || failures != 3)
            throw new InvalidOperationException("A failed read must advance to the next target.");

        var synchronousFailureRound = new TabCpuRound<TabCpuTarget>();
        var synchronousAttempts = 0;
        var synchronousNotStarted = synchronousFailureRound.RunAsync(targets, (_, _) =>
        {
            synchronousAttempts++;
            throw new IOException("fixture failed before a task was returned");
        }, Stopwatch.GetTimestamp, CancellationToken.None).GetAwaiter().GetResult();
        TabCpuTarget? nextTarget = null;
        synchronousFailureRound.RunAsync(targets, (target, _) =>
        {
            nextTarget ??= target;
            return Task.CompletedTask;
        }, Stopwatch.GetTimestamp, CancellationToken.None).GetAwaiter().GetResult();
        if (synchronousNotStarted != 0 || synchronousAttempts != 1 || nextTarget != targets[0])
            throw new InvalidOperationException("A failure before the read task starts must leave the cursor in place.");
    }

    private static void CheckSlowReadStopsAtBudget()
    {
        var targets = Enumerable.Range(0, 8).Select(_ => Target()).ToArray();
        var round = new TabCpuRound<TabCpuTarget>();
        var now = Stopwatch.Frequency;
        var started = round.RunAsync(targets, (_, _) =>
        {
            now += Stopwatch.Frequency * 300 / 1000;
            return Task.CompletedTask;
        }, () => now, CancellationToken.None).GetAwaiter().GetResult();
        if (started != 3)
            throw new InvalidOperationException("A round must stop when its 850 ms budget expires.");
    }

    private static void CheckOwnerAndSessionIdentity()
    {
        var target = Target();
        var session = new SessionInfo(target.Session, "cmd", 123, target.StartedUtcTicks, 1, true, false);
        if (!TabCpuRound<TabCpuTarget>.Matches(target, target.Generation, session) ||
            TabCpuRound<TabCpuTarget>.Matches(target, Guid.NewGuid(), session) ||
            TabCpuRound<TabCpuTarget>.Matches(target, target.Generation, session with { Id = Guid.NewGuid() }) ||
            TabCpuRound<TabCpuTarget>.Matches(target, target.Generation,
                session with { StartedUtcTicks = target.StartedUtcTicks + 1 }) ||
            TabCpuRound<TabCpuTarget>.Matches(target, target.Generation, session with { Exited = true }) ||
            TabCpuRound<TabCpuTarget>.Matches(target, target.Generation, null))
            throw new InvalidOperationException("Only a matching live owner generation and session start may accept a read.");
    }

    private static void CheckFreshness()
    {
        var now = Stopwatch.Frequency * 20L;
        var threeSeconds = Stopwatch.Frequency * 3L;
        var tenSeconds = Stopwatch.Frequency * 10L;
        if (!ResourceFreshness.IsCurrent(now - threeSeconds, now) ||
            ResourceFreshness.IsCurrent(now - threeSeconds - 1, now) ||
            ResourceFreshness.IsCurrent(now + 1, now) ||
            !ResourceFreshness.IsAggregateCurrent(now - tenSeconds, now) ||
            ResourceFreshness.IsAggregateCurrent(now - tenSeconds - 1, now))
            throw new InvalidOperationException("Current readings and aggregates must retain their separate freshness limits.");
    }

    private static TabCpuTarget Target() => new(Guid.NewGuid(), Guid.NewGuid(), 1);
}
