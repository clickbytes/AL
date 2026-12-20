using System.Diagnostics;

namespace AL.Desktop;

// A terminal as the benchmark orchestration sees it. DevTerminal is adapted in BenchRunTargets.cs, so tests need no session.
internal interface IBenchTarget
{
    Guid Id { get; }
    string Label { get; }
    DevShell Shell { get; }
    bool CanWrite { get; }
    bool IsFocused { get; }
    Task<bool> TypeAsync(string text);
    void Notify(string message, bool failed = false);
}

// A finished (or skipped) measurement together with the terminal it belongs to.
internal sealed record BenchOutcome(IBenchTarget Target, BenchResult Result);

// Runs the benchmark engine over one or many terminals: this one, the screen one by one, or the screen at once.
internal static class BenchRunner
{
    internal static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(1);

    internal delegate Task<BenchResult> EngineCall(IBenchTarget target, BenchProfile profile, Guid runId,
        IProgress<string>? progress, CancellationToken cancellation);

    // The real engine; tests pass their own.
    internal static Task<BenchResult> DefaultEngine(IBenchTarget target, BenchProfile profile, Guid runId,
        IProgress<string>? progress, CancellationToken cancellation) =>
        target is BenchRunTarget real
            ? BenchEngine.RunAsync(real.Terminal, profile, runId, progress, cancellation)
            : Task.FromException<BenchResult>(new InvalidOperationException("The default engine needs a real terminal."));

    // Results in terminal order. A cancelled run returns what finished; a terminal that throws becomes a Skipped result.
    internal static async Task<IReadOnlyList<BenchResult>> RunAsync(IReadOnlyList<IBenchTarget> terminals, BenchScope scope,
        BenchProfile profile, EngineCall? engine, CancellationToken cancellation, Guid? runId = null, Func<TimeSpan>? clock = null) =>
        (await RunDetailedAsync(terminals, scope, profile, engine, cancellation, runId, clock)).Select(item => item.Result).ToArray();

    internal static async Task<IReadOnlyList<BenchOutcome>> RunDetailedAsync(IReadOnlyList<IBenchTarget> terminals,
        BenchScope scope, BenchProfile profile, EngineCall? engine, CancellationToken cancellation, Guid? runId = null,
        Func<TimeSpan>? clock = null)
    {
        var run = runId ?? Guid.NewGuid();
        engine ??= DefaultEngine;
        clock ??= MonotonicClock;
        var selected = scope == BenchScope.ThisTerminal ? terminals.Take(1).ToArray() : terminals.ToArray();
        var outcomes = new BenchOutcome?[selected.Length];

        async Task RunAt(int index) =>
            outcomes[index] = await RunOneAsync(selected[index], index + 1, selected.Length, profile, run, engine, clock, cancellation);

        if (scope == BenchScope.ScreenParallel)
            await Task.WhenAll(Enumerable.Range(0, selected.Length).Select(RunAt).ToArray());
        else
            for (var index = 0; index < selected.Length && !cancellation.IsCancellationRequested; index++) await RunAt(index);
        return outcomes.OfType<BenchOutcome>().ToArray();
    }

    private static TimeSpan MonotonicClock() => Stopwatch.GetElapsedTime(0);

    private static async Task<BenchOutcome?> RunOneAsync(IBenchTarget target, int index, int total, BenchProfile profile,
        Guid run, EngineCall engine, Func<TimeSpan> clock, CancellationToken cancellation)
    {
        var started = DateTimeOffset.Now;
        var begin = clock();
        var progress = new Notifier(target, total > 1 ? $"Benchmark {index}/{total}" : "Benchmark", clock);
        try
        {
            var result = await engine(target, profile, run, progress, cancellation);
            progress.Close();
            return new BenchOutcome(target, result);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            progress.Close();
            return null;
        }
        catch (Exception e)
        {
            progress.Close();
            var reason = $"Benchmark failed: {e.Message}";
            target.Notify(reason, true);
            return new BenchOutcome(target, new BenchResult(run, target.Label, target.Shell.ToString(), profile, started,
                TimeSpan.FromTicks(Math.Max(0, (clock() - begin).Ticks)), [], reason));
        }
    }

    // Forwards engine progress to the pane footer at most once per interval; late messages after Close are dropped.
    private sealed class Notifier(IBenchTarget target, string prefix, Func<TimeSpan> clock) : IProgress<string>
    {
        private readonly object gate = new();
        private TimeSpan? last;
        private bool closed;

        internal void Close() { lock (gate) closed = true; }

        public void Report(string value)
        {
            lock (gate)
            {
                if (closed || string.IsNullOrWhiteSpace(value)) return;
                var now = clock();
                if (last is { } previous && now - previous < ProgressInterval) return;
                last = now;
            }
            var text = value.Trim();
            target.Notify($"{prefix} · {text}{(text.EndsWith('…') || text.EndsWith('.') ? "" : "…")}");
        }
    }
}
