using AL.Desktop;

internal static class BenchRunnerChecks
{
    internal static async Task RunAsync()
    {
        await CheckSequentialAsync();
        await CheckParallelAsync();
        await CheckThisTerminalAsync();
        await CheckFailureIsolatedAsync();
        await CheckCancellationAsync();
        CheckProgressThrottle();
        CheckCommands();
        await CheckDeliveryAsync();
        CheckOptions();
        Console.WriteLine("PASS benchmark runner orders, isolates and delivers reports as terminal commands");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Target(string name, DevShell shell = DevShell.PowerShell, bool focused = false, bool canWrite = true) : IBenchTarget
    {
        internal List<string> Typed { get; } = [];
        internal List<(string Message, bool Failed)> Notes { get; } = [];
        public Guid Id { get; } = Guid.NewGuid();
        public string Label { get; } = name;
        public DevShell Shell { get; } = shell;
        public bool CanWrite { get; } = canWrite;
        public bool IsFocused { get; } = focused;
        public Task<bool> TypeAsync(string text) { Typed.Add(text); return Task.FromResult(true); }
        public void Notify(string message, bool failed = false) { lock (Notes) Notes.Add((message, failed)); }
    }

    private static BenchResult Result(IBenchTarget target, Guid run, BenchProfile profile, string? skipped = null) =>
        new(run, target.Label, target.Shell.ToString(), profile, DateTimeOffset.Now, TimeSpan.FromMilliseconds(5), [], skipped);

    private static Target[] Targets(int count) => Enumerable.Range(1, count).Select(i => new Target($"T{i}")).ToArray();

    private static async Task CheckSequentialAsync()
    {
        var targets = Targets(4);
        int active = 0, peak = 0;
        var seenRuns = new HashSet<Guid>();
        var order = new List<string>();
        var results = await BenchRunner.RunAsync(targets, BenchScope.ScreenSequential, BenchProfile.Quick, async (t, p, run, _, _) =>
        {
            peak = Math.Max(peak, Interlocked.Increment(ref active));
            lock (seenRuns) seenRuns.Add(run);
            order.Add(t.Label);
            await Task.Delay(10);
            Interlocked.Decrement(ref active);
            return Result(t, run, p);
        }, CancellationToken.None);
        Require(peak == 1, $"Sequential run overlapped ({peak} at once).");
        Require(string.Join(",", order) == "T1,T2,T3,T4", "Sequential run must follow terminal order.");
        Require(results.Select(r => r.Terminal).SequenceEqual(["T1", "T2", "T3", "T4"]), "Results must keep terminal order.");
        Require(seenRuns.Count == 1 && results.All(r => r.RunId == seenRuns.First()), "All terminals share one run ID.");
    }

    private static async Task CheckParallelAsync()
    {
        var targets = Targets(4);
        int active = 0, peak = 0;
        var gate = new TaskCompletionSource();
        var results = await BenchRunner.RunAsync(targets, BenchScope.ScreenParallel, BenchProfile.Quick, async (t, p, run, _, _) =>
        {
            var now = Interlocked.Increment(ref active);
            lock (targets) peak = Math.Max(peak, now);
            // Nobody finishes until every terminal has started, so a sequential runner would hang here.
            if (now == targets.Length) gate.TrySetResult();
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Interlocked.Decrement(ref active);
            return Result(t, run, p);
        }, CancellationToken.None);
        Require(peak == 4, $"Parallel run must start all terminals at once (peak {peak}).");
        Require(results.Select(r => r.Terminal).SequenceEqual(["T1", "T2", "T3", "T4"]), "Parallel results keep terminal order.");
    }

    private static async Task CheckThisTerminalAsync()
    {
        var targets = Targets(3);
        var ran = new List<string>();
        var results = await BenchRunner.RunAsync(targets, BenchScope.ThisTerminal, BenchProfile.Standard, (t, p, run, _, _) =>
        {
            ran.Add(t.Label);
            return Task.FromResult(Result(t, run, p));
        }, CancellationToken.None);
        Require(ran.SequenceEqual(["T1"]) && results.Count == 1 && results[0].Profile == BenchProfile.Standard,
            "ThisTerminal runs only the first terminal with the chosen profile.");
    }

    private static async Task CheckFailureIsolatedAsync()
    {
        foreach (var scope in new[] { BenchScope.ScreenSequential, BenchScope.ScreenParallel })
        {
            var targets = Targets(3);
            var results = await BenchRunner.RunAsync(targets, scope, BenchProfile.Quick, (t, p, run, _, _) =>
                t.Label == "T2" ? throw new InvalidOperationException("boom") : Task.FromResult(Result(t, run, p)),
                CancellationToken.None);
            Require(results.Count == 3, $"{scope}: a failing terminal must not drop the others.");
            Require(results[1].Skipped is { } reason && reason.Contains("boom") && results[1].Metrics.Count == 0,
                $"{scope}: the failing terminal becomes a Skipped result.");
            Require(results[0].Skipped is null && results[2].Skipped is null, $"{scope}: other terminals still measure.");
            Require(targets[1].Notes.Any(n => n.Failed && n.Message.Contains("boom")), $"{scope}: the failure is shown in the pane.");
        }
    }

    private static async Task CheckCancellationAsync()
    {
        var targets = Targets(4);
        using var cancel = new CancellationTokenSource();
        var started = new List<string>();
        var results = await BenchRunner.RunAsync(targets, BenchScope.ScreenSequential, BenchProfile.Quick, (t, p, run, _, token) =>
        {
            started.Add(t.Label);
            if (t.Label == "T2") cancel.Cancel();
            return Task.FromResult(Result(t, run, p));
        }, cancel.Token);
        Require(started.SequenceEqual(["T1", "T2"]), "Cancelling stops the next terminals from starting.");
        Require(results.Count == 2, "Cancelling returns the partial results.");

        using var second = new CancellationTokenSource();
        var parallel = await BenchRunner.RunAsync(targets, BenchScope.ScreenParallel, BenchProfile.Quick, async (t, p, run, _, token) =>
        {
            if (t.Label == "T3") { second.Cancel(); token.ThrowIfCancellationRequested(); }
            await Task.Yield();
            return Result(t, run, p);
        }, second.Token);
        Require(parallel.All(r => r.Terminal != "T3") && parallel.Count >= 1, "A cancelled terminal is left out, the others stay.");
    }

    private static void CheckProgressThrottle()
    {
        var target = new Target("T1");
        var now = TimeSpan.Zero;
        var engineDone = BenchRunner.RunAsync([target, new Target("T2")], BenchScope.ScreenSequential, BenchProfile.Quick, (t, p, run, progress, _) =>
        {
            if (t.Label == "T2") return Task.FromResult(Result(t, run, p));
            progress!.Report("echo latency");
            now += TimeSpan.FromMilliseconds(400);
            progress.Report("dropped");
            now += TimeSpan.FromMilliseconds(700);
            progress.Report("throughput.");
            return Task.FromResult(Result(t, run, p));
        }, CancellationToken.None, clock: () => now);
        engineDone.GetAwaiter().GetResult();
        var shown = target.Notes.Select(n => n.Message).ToArray();
        Require(shown.SequenceEqual(["Benchmark 1/2 · echo latency…", "Benchmark 1/2 · throughput."]),
            $"Progress is throttled and numbered: {string.Join(" | ", shown)}");
    }

    private static void CheckCommands()
    {
        Require(BenchReportDelivery.ShowCommand(DevShell.PowerShell, @"F:\Dev Dir\it's.txt") ==
            "Get-Content -LiteralPath 'F:\\Dev Dir\\it''s.txt' -Encoding UTF8\r", "PowerShell command must double apostrophes.");
        Require(BenchReportDelivery.PowerShellQuote("a\u2019b") == "'a\u2019\u2019b'", "Curly apostrophes are quotes in PowerShell too.");
        Require(BenchReportDelivery.ShowCommand(DevShell.Cmd, @"F:\Dev Dir\it's.txt") == "type \"F:\\Dev Dir\\it's.txt\"\r",
            "cmd command quotes the path with double quotes.");
        Require(BenchReportDelivery.ShowCommand(DevShell.Cmd, @"F:\100%\r.txt") is null, "cmd path with % is not typed.");
        Require(BenchReportDelivery.ShowCommand(DevShell.Ssh, @"F:\r.txt") is null && BenchReportDelivery.ShowCommand(DevShell.Other, @"F:\r.txt") is null,
            "SSH and unknown shells get no command.");
        Require(BenchReportDelivery.PathFor(@"F:\d\run.txt", 1, 3) == @"F:\d\run.t2.txt" && BenchReportDelivery.PathFor(@"F:\d\run.txt", 0, 1) == @"F:\d\run.txt",
            "Per-terminal report files are numbered, a single one keeps the name.");
    }

    private sealed class Backend : IBenchReportBackend
    {
        internal Dictionary<string, string> Files { get; } = [];
        internal List<string> Calls { get; } = [];
        public IReadOnlyList<BenchResult>? LoadPrevious(string shell) { Calls.Add("load"); return null; }
        public string Format(IReadOnlyList<BenchResult> results, IReadOnlyList<BenchResult>? previous) =>
            "REPORT " + string.Join("+", results.Select(r => r.Terminal));
        public string Save(IReadOnlyList<BenchResult> results) { Calls.Add("save"); return "saved"; }
        public string ReportPath(Guid runId) => @"F:\Dev Dir\it's\run.txt";
        public void WriteText(string path, string text) => Files[path] = text;
    }

    private static async Task CheckDeliveryAsync()
    {
        var ps = new Target("PS", DevShell.PowerShell);
        var cmd = new Target("CMD", DevShell.Cmd, focused: true);
        var ssh = new Target("SSH", DevShell.Ssh);
        var run = Guid.NewGuid();
        BenchOutcome[] outcomes = [.. new[] { ps, cmd, ssh }.Select(t => new BenchOutcome(t, Result(t, run, BenchProfile.Quick)))];
        IBenchTarget[] screen = [ps, cmd, ssh];

        var each = new Backend();
        var deliveries = await BenchReportDelivery.DeliverAsync(outcomes, screen, BenchReportPlacement.EachTerminal, run, each);
        Require(ps.Typed.Single().StartsWith("Get-Content -LiteralPath '") && ps.Typed[0].EndsWith("\r"), "PowerShell terminal prints its report.");
        Require(ps.Typed[0].Contains("it''s\\run.t1.txt"), "Each terminal has its own file.");
        Require(cmd.Typed.Single().StartsWith("type \"") && cmd.Typed[0].Contains("run.t2.txt"), "cmd terminal prints its own report.");
        Require(ssh.Typed.Count == 0 && ssh.Notes.Any(n => n.Failed && n.Message.Contains("remote terminal") && n.Message.Contains("run.t3.txt")),
            "SSH terminal gets a note with the reason and the file.");
        Require(each.Files.Count == 3 && each.Files[@"F:\Dev Dir\it's\run.t1.txt"] == "REPORT PS", "One report file per terminal with only its result.");
        Require(deliveries.Count(d => d.Printed) == 2, "Two of three reports are printed.");
        Require(each.Calls.IndexOf("save") > each.Calls.LastIndexOf("load"), "Previous runs are loaded before the new run is saved.");
        Require(each.Calls.Count(c => c == "save") == 1, "The run is saved once.");

        ps.Typed.Clear(); cmd.Typed.Clear(); ssh.Notes.Clear();
        var one = new Backend();
        deliveries = await BenchReportDelivery.DeliverAsync(outcomes, screen, BenchReportPlacement.OneTerminal, run, one);
        Require(ps.Typed.Count == 0 && cmd.Typed.Count == 1 && ssh.Typed.Count == 0, "A combined report goes to the focused terminal only.");
        Require(one.Files.Single().Value == "REPORT PS+CMD+SSH" && deliveries.Count == 1, "The combined report holds every result.");

        // Focused terminal that cannot print: the report moves to a terminal that can.
        var remote = new Target("R", DevShell.Ssh, focused: true);
        var local = new Target("L", DevShell.PowerShell);
        Require(ReferenceEquals(BenchReportDelivery.PickReportTarget([remote, local]), local), "Fallback to a terminal that can print.");
        Require(ReferenceEquals(BenchReportDelivery.PickReportTarget([local, remote]), local), "Printable terminal wins when none printable is focused.");
        Require(ReferenceEquals(BenchReportDelivery.PickReportTarget([remote]), remote), "With no printable terminal the focused one gets the note.");
        var readOnly = new Target("RO", canWrite: false);
        var blocked = await BenchReportDelivery.DeliverAsync([new BenchOutcome(readOnly, Result(readOnly, run, BenchProfile.Quick))],
            [readOnly], BenchReportPlacement.EachTerminal, run, new Backend());
        Require(!blocked[0].Printed && readOnly.Notes.Any(n => n.Message.Contains("not writable")), "A read-only terminal gets a note.");
    }

    private static void CheckOptions()
    {
        Require(!BenchOptions.Default.NeedsConfirmation, "The default run needs no confirmation.");
        Require(new BenchOptions(BenchScope.ScreenParallel, BenchProfile.Quick, BenchReportPlacement.EachTerminal).NeedsConfirmation, "Parallel asks first.");
        Require(new BenchOptions(BenchScope.ThisTerminal, BenchProfile.Soak, BenchReportPlacement.EachTerminal).NeedsConfirmation, "Soak asks first.");
        Require(new BenchOptions(BenchScope.ThisTerminal, BenchProfile.Quick, BenchReportPlacement.OneTerminal).Normalized.Placement ==
            BenchReportPlacement.EachTerminal, "One terminal has nothing to merge.");
    }
}
