using AL.Desktop;
using AL.Session.Contracts;

internal static class ChaosChecks
{
    internal static void Run()
    {
        CheckFloodCommands();
        CheckFloodAvailability();
        CheckVerdicts();
        CheckFrameStats();
        CheckFault();
        CheckOrphans();
        CheckChurnLoopAsync().GetAwaiter().GetResult();
        Console.WriteLine("PASS chaos flood commands, verdicts, frame statistics and ceilings");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckFloodCommands()
    {
        var powershell = ChaosFlood.Build(DevShell.PowerShell, 100_000, 123456);
        Require(powershell == "1..100000 | ForEach-Object { \"flood $_ \" + ('x' * 60) }; \"flood-d\" + \"one-123456\"\r",
            "PowerShell flood command changed.");
        var cmd = ChaosFlood.Build(DevShell.Cmd, 1_000_000, 654321);
        Require(cmd is not null && cmd.StartsWith("(for /L %i in (1,1,1000000) do @echo flood %i x", StringComparison.Ordinal) &&
            cmd.EndsWith(" & echo flood-d^one-654321\r", StringComparison.Ordinal), "cmd flood command changed.");
        Require(ChaosFlood.Build(DevShell.Ssh, 100, 1) is null && ChaosFlood.Build(DevShell.Other, 100, 1) is null &&
            ChaosFlood.Build(DevShell.Cmd, 0, 1) is null, "Only local PowerShell and cmd have a flood.");
        foreach (var text in new[] { powershell, cmd })
            Require(!text!.Contains(ChaosFlood.Marker(123456)) && !text.Contains(ChaosFlood.Marker(654321)),
                "The typed command must not contain its own completion marker.");
        Require(ChaosFlood.Interrupt == "\u0003", "Stop must send Ctrl+C.");
        Require(ChaosFlood.Ceiling(1_000_000) > ChaosFlood.Ceiling(100_000) && ChaosFlood.Ceiling(1_000_000) < TimeSpan.FromHours(1),
            "The flood ceiling must grow with the size but stay bounded.");
        Require(ChaosFlood.Describe(100_000, TimeSpan.FromSeconds(10)) == "Flood 100,000 lines · 10.0 s · 10,000 lines/s",
            "Flood summary text changed.");

        var done = Frame([new TerminalRun(3, 0, "flood-done-42", 0, 0)], []);
        var old = Frame([new TerminalRun(3, 0, "flood-done-41", 0, 0)], []);
        Require(ChaosFlood.IsFinished(done, ChaosFlood.Marker(42)), "The marker on screen ends the flood.");
        Require(!ChaosFlood.IsFinished(old, ChaosFlood.Marker(42)) && !ChaosFlood.IsFinished(null, ChaosFlood.Marker(42)),
            "A marker of an older run must not end this one.");
        Require(ChaosFlood.IsFinished(Frame([], ["flood-done-42"]), ChaosFlood.Marker(42)), "The marker may have scrolled into history.");
    }

    private static TerminalFrame Frame(TerminalRun[] runs, string[] history) =>
        new(0, 80, 24, 0, 0, true, false, false, runs, history);

    private static void CheckFloodAvailability()
    {
        Require(ChaosFlood.Unavailable(DevShell.PowerShell, true, false) is null && ChaosFlood.Unavailable(DevShell.Cmd, true, false) is null,
            "PowerShell and cmd with input control can flood.");
        Require(ChaosFlood.Unavailable(DevShell.Ssh, true, false) is { Length: > 0 }, "SSH has no flood.");
        Require(ChaosFlood.Unavailable(DevShell.Other, true, false) is { Length: > 0 }, "Other shells have no flood.");
        Require(ChaosFlood.Unavailable(DevShell.PowerShell, false, false) is { Length: > 0 }, "A read-only terminal cannot flood.");
        Require(ChaosFlood.Unavailable(DevShell.PowerShell, true, true) is { Length: > 0 }, "Only one flood at a time.");
    }

    private static ChaosMetrics Metrics(int handles = 800, int threads = 40, long working = 200 << 20, long heap = 30 << 20, int panes = 2) =>
        new(handles, threads, working, heap, panes);

    private static void CheckVerdicts()
    {
        var limits = ChaosThresholds.Default;
        var baseline = Metrics();
        var pass = ChaosVerdict.Evaluate("Churn panes", 50, baseline,
            Metrics(handles: 800 + limits.Handles, threads: 40 + limits.Threads, heap: (30 << 20) + limits.ManagedBytes), limits);
        Require(pass.Pass && pass.Summary.StartsWith("PASS · Churn panes · 50 cycles", StringComparison.Ordinal),
            "Growth exactly at the limits is still a pass.");
        var handles = ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(handles: 800 + limits.Handles + 1), limits);
        Require(!handles.Pass && handles.Summary.Contains("handles +65 (limit +64)", StringComparison.Ordinal) &&
            handles.Summary.Contains("handles 800→865", StringComparison.Ordinal), "Handle growth above the limit must fail with numbers.");
        var memory = ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(heap: (30 << 20) + (17 << 20)), limits);
        Require(!memory.Pass && memory.Summary.Contains("heap +17 MB (limit +16 MB)", StringComparison.Ordinal), "Heap growth above the limit must fail.");
        var set = ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(working: (200 << 20) + (97 << 20)), limits);
        Require(!set.Pass && set.Summary.Contains("working set +97 MB", StringComparison.Ordinal), "Working set growth above the limit must fail.");
        var threads = ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(threads: 49), limits);
        Require(!threads.Pass, "Thread growth above the limit must fail.");
        Require(ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(handles: 100, heap: 1 << 20), limits).Pass,
            "Shrinking is never a failure.");
        var panes = ChaosVerdict.Evaluate("Churn panes", 50, baseline, Metrics(panes: 3), limits);
        Require(!panes.Pass && panes.Summary.Contains("panes 2→3", StringComparison.Ordinal), "A different pane count must fail.");
        var leaked = ChaosVerdict.Evaluate("Churn sessions", 20, baseline, baseline, limits, leaked: 2);
        Require(!leaked.Pass && leaked.Leaked == 2 && leaked.Summary.Contains("2 leaked session(s)", StringComparison.Ordinal),
            "Leaked sessions must fail the run.");

        Require(ChaosVerdict.ForConnectionLoss(true, true, true, true, TimeSpan.FromSeconds(1.25)).Pass, "A clean reconnect passes.");
        foreach (var (reconnected, same, survived, closed) in new[]
            { (false, true, true, true), (true, false, true, true), (true, true, false, true), (true, true, true, false) })
            Require(!ChaosVerdict.ForConnectionLoss(reconnected, same, survived, closed, TimeSpan.Zero).Pass,
                "Any broken step of the connection loss test must fail.");
    }

    private static void CheckFrameStats()
    {
        var stats = new ChaosFrameStats();
        var empty = stats.Snapshot(TimeSpan.Zero);
        Require(empty.Frames == 0 && empty.Hitches == 0 && empty.Format() == "no frames yet", "An empty history reports no frames.");

        stats.AddFrame(TimeSpan.FromSeconds(1), 16);
        stats.AddFrame(TimeSpan.FromSeconds(2), 18);
        stats.AddFrame(TimeSpan.FromSeconds(3), 120);
        stats.AddFrame(TimeSpan.FromSeconds(4), 50);
        var now = stats.Snapshot(TimeSpan.FromSeconds(4));
        Require(now.Frames == 4 && now.MaxMs == 120 && Math.Abs(now.AverageMs - 51) < 1e-9 && now.Hitches == 1,
            "Average, maximum and hitches (strictly above 50 ms) are computed over the window.");
        Require(now.Format() == "frame 51.0 avg · 120.0 max ms\nhitches >50 ms: 1 / 5 s", "HUD text changed.");

        // The window is five seconds: at 8 s only frames from 3 s on remain, at 10 s none.
        var later = stats.Snapshot(TimeSpan.FromSeconds(8));
        Require(later.Frames == 2 && later.MaxMs == 120 && later.Hitches == 1, "Old frames slide out of the window.");
        Require(stats.Snapshot(TimeSpan.FromSeconds(10)).Frames == 0, "The window can become empty again.");
        stats.AddFrame(TimeSpan.FromSeconds(11), -1);
        stats.AddFrame(TimeSpan.FromSeconds(11), double.NaN);
        Require(stats.Snapshot(TimeSpan.FromSeconds(11)).Frames == 0, "Invalid frame times are ignored.");
        stats.AddFrame(TimeSpan.FromSeconds(11), 10);
        stats.Clear();
        Require(stats.Snapshot(TimeSpan.FromSeconds(11)).Frames == 0, "Clear empties the history.");
    }

    private static void CheckFault()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var fault = new ChaosFault(() => now);
        Require(!fault.IsActive, "A fault starts off.");
        fault.Start(TimeSpan.FromSeconds(15));
        Require(fault.IsActive, "A started fault is on.");
        now += TimeSpan.FromSeconds(14.9);
        Require(fault.IsActive, "A fault lasts for its whole duration.");
        now += TimeSpan.FromSeconds(0.2);
        Require(!fault.IsActive, "A fault ends by itself.");
        fault.Start(TimeSpan.FromSeconds(5));
        fault.Clear();
        Require(!fault.IsActive, "A fault can be cleared early.");
    }

    private static void CheckOrphans()
    {
        var kept = new ChaosSession(Guid.NewGuid(), 10, 1);
        var gone = new ChaosSession(Guid.NewGuid(), 11, 2);
        var running = new ChaosSession(Guid.NewGuid(), 12, 3);
        SessionInfo Info(ChaosSession session, bool exited) => new(session.Id, "cmd", session.ProcessId, session.StartedUtcTicks, 1, true, exited);
        SessionInfo[] inventory = [Info(kept, false), Info(gone, true), new(Guid.NewGuid(), "cmd", 99, 9, 1, true, false)];
        var orphans = ChaosSessions.FindOrphans([kept, gone, running], inventory, session => session == running);
        Require(orphans.Count == 2 && orphans.Contains(kept) && orphans.Contains(running),
            "Listed live sessions and sessions with a running process are orphans; unrelated sessions are ignored.");
        Require(ChaosSessions.FindOrphans([gone], [], _ => false).Count == 0, "Closed sessions are not orphans.");
        Require(!ChaosSessions.ProcessAlive(new ChaosSession(Guid.NewGuid(), int.MaxValue, 0)), "A missing process is not alive.");
    }

    private static async Task CheckChurnLoopAsync()
    {
        Require(ChaosChurn.PaneCycles == 50 && ChaosChurn.SessionCycles == 20, "Ceilings are 50 pane and 20 session cycles.");
        Require(ChaosChurn.Clamp(500, ChaosChurn.PaneCycles) == 50 && ChaosChurn.Clamp(99, ChaosChurn.SessionCycles) == 20 &&
            ChaosChurn.Clamp(0, 50) == 1 && ChaosChurn.Clamp(-3, 20) == 1 && ChaosChurn.Clamp(7, 50) == 7, "Requested cycles are clamped.");

        var ran = 0;
        var messages = new List<string>();
        var verdict = await ChaosChurn.RunAsync("Test", 1000, 50, () => 2,
            (_, _) => { ran++; return Task.FromResult<string?>(null); }, () => Task.FromResult(0), messages.Add, CancellationToken.None,
            new ChaosThresholds(int.MaxValue, int.MaxValue, long.MaxValue, long.MaxValue));
        Require(ran == 50 && verdict.Pass && verdict.Summary.Contains("50 cycles", StringComparison.Ordinal), "The loop never exceeds its ceiling.");
        Require(messages.Count == 10, "Progress is reported every five cycles.");

        ran = 0;
        var stopped = await ChaosChurn.RunAsync("Test", 20, 20, () => 2,
            (index, _) => { ran++; return Task.FromResult<string?>(index == 3 ? "boom" : null); }, () => Task.FromResult(0), _ => { },
            CancellationToken.None, new ChaosThresholds(int.MaxValue, int.MaxValue, long.MaxValue, long.MaxValue));
        Require(ran == 3 && !stopped.Pass && stopped.Summary.StartsWith("FAIL · stopped: boom", StringComparison.Ordinal),
            "A failing cycle stops the run and fails it.");

        using var cancel = new CancellationTokenSource();
        ran = 0;
        var cancelled = await ChaosChurn.RunAsync("Test", 20, 20, () => 2,
            (_, _) => { ran++; cancel.Cancel(); return Task.FromResult<string?>(null); }, () => Task.FromResult(1), _ => { }, cancel.Token,
            new ChaosThresholds(int.MaxValue, int.MaxValue, long.MaxValue, long.MaxValue));
        Require(ran == 1 && !cancelled.Pass && cancelled.Leaked == 1, "Cancelling stops the run and keeps the leak count.");
    }
}
