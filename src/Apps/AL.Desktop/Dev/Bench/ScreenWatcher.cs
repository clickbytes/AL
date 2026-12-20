using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

// When a condition became true: Arrived is the first frame that satisfied it, Drawn the first paint of such a frame.
// Both are Stopwatch timestamps. Drawn is null when the view did not paint in time (hidden pane, minimized window).
internal readonly record struct ScreenHit(long Arrived, long? Drawn)
{
    internal long Seen => Drawn ?? Arrived;
}

// Watches one terminal for a condition on its screen. One expectation at a time: Expect, then send input, then WaitAsync.
internal sealed class ScreenWatcher : IDisposable
{
    private static readonly TimeSpan DrawGrace = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(25);
    private readonly DevTerminal terminal;
    private volatile Expectation? active;
    private int drawMisses;
    private bool drawSeen;

    internal ScreenWatcher(DevTerminal terminal)
    {
        this.terminal = terminal;
        terminal.Controller.Changed += OnFrame;
        terminal.Controller.OutputChanged += OnFrame;
        terminal.View.Drawn += OnDrawn;
    }

    // False once painting was never observed, so later waits stop paying the grace period.
    internal bool PaintObserved => drawSeen || drawMisses < 3;

    private sealed class Expectation(Func<TerminalFrame, bool> condition)
    {
        internal Func<TerminalFrame, bool> Condition { get; } = condition;
        internal TaskCompletionSource<long> Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<long> Drawn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal void Expect(Func<TerminalFrame, bool> condition) => active = new Expectation(condition);

    private void OnFrame()
    {
        if (active is { } expectation && terminal.Controller.Frame is { } frame && !expectation.Arrived.Task.IsCompleted &&
            expectation.Condition(frame))
            expectation.Arrived.TrySetResult(Stopwatch.GetTimestamp());
    }

    private void OnDrawn(TerminalFrame frame)
    {
        if (active is not { } expectation || expectation.Drawn.Task.IsCompleted || !expectation.Condition(frame)) return;
        var now = Stopwatch.GetTimestamp();
        expectation.Arrived.TrySetResult(now);
        expectation.Drawn.TrySetResult(now);
    }

    // Null when the condition did not hold within the timeout. Cancellation throws.
    internal async Task<ScreenHit?> WaitAsync(TimeSpan timeout, CancellationToken cancellation)
    {
        var expectation = active ?? throw new InvalidOperationException("Call Expect first.");
        var begin = Stopwatch.GetTimestamp();
        try
        {
            while (!expectation.Arrived.Task.IsCompleted)
            {
                cancellation.ThrowIfCancellationRequested();
                if (Stopwatch.GetElapsedTime(begin) > timeout) return null;
                await Task.WhenAny(expectation.Arrived.Task, Task.Delay(Poll, cancellation));
                OnFrame(); // covers a frame that arrived without an event
            }
            var arrived = await expectation.Arrived.Task;
            if (!expectation.Drawn.Task.IsCompleted && PaintObserved)
                await Task.WhenAny(expectation.Drawn.Task, Task.Delay(DrawGrace, cancellation));
            long? drawn = expectation.Drawn.Task.IsCompletedSuccessfully ? expectation.Drawn.Task.Result : null;
            if (drawn is null) drawMisses++;
            else drawSeen = true;
            return new ScreenHit(arrived, drawn);
        }
        finally
        {
            active = null;
        }
    }

    public void Dispose()
    {
        active = null;
        terminal.Controller.Changed -= OnFrame;
        terminal.Controller.OutputChanged -= OnFrame;
        terminal.View.Drawn -= OnDrawn;
    }
}
