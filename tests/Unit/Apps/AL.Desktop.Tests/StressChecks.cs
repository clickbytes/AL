using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;

internal static class StressChecks
{
    private const long Start = 5_000_000_000;

    internal static async Task RunAsync()
    {
        CheckParser();
        CheckCeilings();
        CheckCommandLine();
        CheckAvailability();
        CheckCpuPlan();
        CheckCpuVerdicts();
        CheckMemoryVerdicts();
        CheckProcessVerdicts();
        await CheckMonitorAsync();
        CheckRunnerSmoke();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static StressSpec Ok(params string[] args)
    {
        var result = StressArguments.Parse(args);
        return result.Spec ?? throw new InvalidOperationException($"'{string.Join(' ', args)}' was rejected: {result.Error}");
    }

    private static void Rejected(string expected, params string[] args)
    {
        var result = StressArguments.Parse(args);
        Check(result.Spec is null && result.Error!.Contains(expected, StringComparison.OrdinalIgnoreCase),
            $"'{string.Join(' ', args)}' should be rejected with '{expected}', got '{result.Error}'");
    }

    private static void CheckParser()
    {
        var directory = @"C:\Dev Dir\it's";
        foreach (var spec in new StressSpec[]
        {
            new(StressKind.Cpu, "run-1", 30, Percent: 50),
            new(StressKind.Memory, "run_2", 15, Mib: 256, StopDirectory: directory),
            new(StressKind.Processes, "r3", 15, Count: 32),
            new(StressKind.Idle, "r4", 7)
        })
            Check(Ok(StressArguments.Serialize(spec)) == spec, $"{spec.Kind} did not survive serialize and parse.");
        Rejected("unknown kind", "--dev-stress", "gpu");
        Rejected("expected", "cpu");
        Rejected("missing --percent", "--dev-stress", "cpu", "--seconds", "5", "--run", "a");
        Rejected("not valid for", "--dev-stress", "cpu", "--percent", "5", "--mib", "5", "--seconds", "5", "--run", "a");
        Rejected("given twice", "--dev-stress", "cpu", "--percent", "5", "--percent", "6", "--seconds", "5", "--run", "a");
        Rejected("needs a value", "--dev-stress", "cpu", "--percent");
        Rejected("whole number", "--dev-stress", "cpu", "--percent", "5.5", "--seconds", "5", "--run", "a");
        Rejected("whole number", "--dev-stress", "cpu", "--percent", "abc", "--seconds", "5", "--run", "a");
        foreach (var id in new[] { "", "../x", "a b", "a\\b", new string('a', 33) })
            Rejected("run id", "--dev-stress", "cpu", "--percent", "5", "--seconds", "5", "--run", id);
        Rejected("--dir", "--dev-stress", "cpu", "--percent", "5", "--seconds", "5", "--run", "a", "--dir", "zz");
        Rejected("--dir", "--dev-stress", "cpu", "--percent", "5", "--seconds", "5", "--run", "a", "--dir", Convert.ToHexString("relative"u8));
    }

    private static void CheckCeilings()
    {
        (string Option, string Kind, int Max)[] cases =
            [("--percent", "cpu", 80), ("--mib", "memory", 1024), ("--count", "processes", 64)];
        foreach (var (option, kind, max) in cases)
        {
            Ok("--dev-stress", kind, option, max.ToString(), "--seconds", "60", "--run", "a");
            Ok("--dev-stress", kind, option, "1", "--seconds", "1", "--run", "a");
            Rejected("exceeds", "--dev-stress", kind, option, (max + 1).ToString(), "--seconds", "5", "--run", "a");
            Rejected("at least 1", "--dev-stress", kind, option, "0", "--seconds", "5", "--run", "a");
            Rejected("at least 1", "--dev-stress", kind, option, "-3", "--seconds", "5", "--run", "a");
            Rejected("exceeds", "--dev-stress", kind, option, "99999999999999999999", "--seconds", "5", "--run", "a");
        }
        Rejected("exceeds the ceiling of 60", "--dev-stress", "cpu", "--percent", "5", "--seconds", "61", "--run", "a");
        Rejected("at least 1", "--dev-stress", "cpu", "--percent", "5", "--seconds", "0", "--run", "a");
        Console.WriteLine("PASS stress arguments parse and reject values above the ceilings");
    }

    private static void CheckCommandLine()
    {
        var spec = new StressSpec(StressKind.Cpu, "abc", 30, Percent: 50);
        var args = "'--dev-stress','cpu','--percent','50','--seconds','30','--run','abc'";
        Equal($"Start-Process -FilePath 'C:\\Program Files\\AL\\AL.Desktop.exe' -ArgumentList {args} -WindowStyle Hidden\r",
            StressCommandLine.Build(DevShell.PowerShell, @"C:\Program Files\AL\AL.Desktop.exe", spec));
        Equal($"Start-Process -FilePath 'C:\\It''s here\\a ‘‘b’’\\AL.Desktop.exe' -ArgumentList {args} -WindowStyle Hidden\r",
            StressCommandLine.Build(DevShell.PowerShell, @"C:\It's here\a ‘b’\AL.Desktop.exe", spec));
        Equal("start \"\" /b \"C:\\Program Files\\AL\\AL.Desktop.exe\" --dev-stress cpu --percent 50 --seconds 30 --run abc\r",
            StressCommandLine.Build(DevShell.Cmd, @"C:\Program Files\AL\AL.Desktop.exe", spec));
        Equal("start \"\" /b \"C:\\It's\\AL.Desktop.exe\" --dev-stress cpu --percent 50 --seconds 30 --run abc\r",
            StressCommandLine.Build(DevShell.Cmd, @"C:\It's\AL.Desktop.exe", spec));
        Check(StressCommandLine.Build(DevShell.Cmd, @"C:\100%\AL.Desktop.exe", spec) is null, "cmd must refuse % in the path.");
        Check(StressCommandLine.Build(DevShell.PowerShell, "C:\\a\nb.exe", spec) is null, "A control character in the path must be refused.");
        Check(StressCommandLine.Build(DevShell.Other, @"C:\a.exe", spec) is null, "Other shells get no command.");
        Check(StressCommandLine.Build(DevShell.Ssh, @"C:\a.exe", spec) is null, "SSH gets no command.");
        var custom = spec with { StopDirectory = @"C:\My Dir" };
        Check(StressCommandLine.Build(DevShell.PowerShell, @"C:\a.exe", custom)!.Contains(Convert.ToHexString("C:\\My Dir"u8)),
            "A custom stop directory must travel as hex.");
        Console.WriteLine("PASS stress command lines quote paths for PowerShell and cmd");
    }

    private static void Equal(string expected, string? actual) =>
        Check(expected == actual, $"Expected:\n{expected}\nActual:\n{actual}");

    private static void CheckAvailability()
    {
        Check(StressAvailability.Reason(DevShell.PowerShell, "PowerShell 7", true, false, @"C:\AL.Desktop.exe") is null, "PowerShell must be allowed.");
        Check(StressAvailability.Reason(DevShell.Cmd, "cmd", true, false, @"C:\AL.Desktop.exe") is null, "cmd must be allowed.");
        Check(StressAvailability.Reason(DevShell.Other, "Git Bash", true, false, @"C:\a.exe") is { } other &&
            other == "Stress tests need PowerShell or cmd; this terminal runs Git Bash.", "Other shells need the shell reason.");
        Check(StressAvailability.Reason(DevShell.Ssh, "SSH", true, false, @"C:\a.exe")!.Contains("remote"), "SSH is remote.");
        Check(StressAvailability.Reason(DevShell.PowerShell, "", false, false, @"C:\a.exe")!.Contains("read-only"), "A read-only terminal is refused.");
        Check(StressAvailability.Reason(DevShell.PowerShell, "", true, true, @"C:\a.exe")!.Contains("already running"), "One run per terminal.");
        Check(StressAvailability.Reason(DevShell.PowerShell, "", true, false, null)!.Contains("path"), "A missing process path is refused.");
        Check(StressAvailability.Reason(DevShell.PowerShell, "", true, false, @"C:\Program Files\dotnet\dotnet.exe")!.Contains("dotnet"),
            "The dotnet host cannot run the helper.");
        Check(StressPresets.All.Select(p => p.Id).Distinct().Count() == 6 && StressPresets.All.All(p => p.Title.StartsWith("Dev · ")),
            "Presets need unique ids and Dev titles.");
        Check(StressPresets.All.Where(p => p.Confirmation is not null).Select(p => p.Id).SequenceEqual(["dev.stress.cpu80", "dev.stress.mem1024"]),
            "Only 80% CPU and 1 GiB ask for confirmation.");
        Console.WriteLine("PASS stress commands explain why they are unavailable");
    }

    private static void CheckCpuPlan()
    {
        var (threads, duty) = StressCpuLoad.Plan(50, 16);
        Check(threads == 8 && Math.Abs(duty - 1) < 1e-9, $"50% of 16 CPUs should be 8 busy threads, got {threads} at {duty}.");
        (threads, duty) = StressCpuLoad.Plan(25, 6);
        Check(threads == 2 && Math.Abs(duty - 0.75) < 1e-9, $"25% of 6 CPUs is 1.5 cores: 2 threads at 0.75, got {threads} at {duty}.");
        (threads, duty) = StressCpuLoad.Plan(1, 2);
        Check(threads == 1 && Math.Abs(duty - 0.02) < 1e-9, "1% of 2 CPUs is one thread at 0.02.");
        (threads, duty) = StressCpuLoad.Plan(80, 4);
        Check(threads == 4 && Math.Abs(duty - 0.8) < 1e-9, "80% of 4 CPUs is four threads at 0.8.");
    }

    private static long At(double seconds) => Start + (long)(seconds * Stopwatch.Frequency);

    private static TerminalResourceSample Cpu(double second, int? basisPoints, int? applied = null) =>
        new(At(second), basisPoints, null, applied);

    private static TerminalResourceSample Mem(double second, double mib, double? peakMib = null) =>
        new(At(second), 0, (ulong)(mib * (1 << 20)), null, peakMib is { } p ? (ulong)(p * (1 << 20)) : null);

    private static StressObservation Observe(StressSpec spec, IEnumerable<TerminalResourceSample> samples,
        IEnumerable<(double Second, int Count)>? processes = null, StressObservedLimits? limits = null) =>
        new(spec, Start, samples.ToArray(), (processes ?? []).Select(p => new ProcessReading(At(p.Second), p.Count)).ToArray(),
            limits ?? new());

    // One reading per second from -5 to the end of the monitor window.
    private static IEnumerable<int> Seconds(StressSpec spec) =>
        Enumerable.Range(-5, spec.Seconds + 5 + (int)StressVerdict.MonitorDuration(spec).TotalSeconds);

    private static void Expect(bool pass, string contains, StressOutcome outcome, string what)
    {
        Check(outcome.Passed == pass && outcome.Summary.Contains(contains, StringComparison.OrdinalIgnoreCase),
            $"{what}: expected {(pass ? "PASS" : "FAIL")} containing '{contains}', got {(outcome.Passed ? "PASS" : "FAIL")} '{outcome.Summary}'");
    }

    private static void CheckCpuVerdicts()
    {
        var spec = new StressSpec(StressKind.Cpu, "a", 30, Percent: 50);
        // Load from second 1 to 31; the counters see it as ramp, steady, drop.
        StressOutcome Judge(Func<int, int> usage, Func<int, int?>? applied = null, StressSpec? other = null) =>
            StressVerdict.Evaluate(Observe(other ?? spec, Seconds(other ?? spec).Select(s => Cpu(s, usage(s), applied?.Invoke(s)))));
        int Loaded(int s, int value) => s is >= 1 and <= 31 ? value : 30;
        Expect(true, "target 50.0%", Judge(s => Loaded(s, 4800)), "unlimited, near target");
        Expect(true, "target", Judge(s => Loaded(s, 6700)), "unlimited, edge of +35%");
        Expect(false, "target", Judge(s => Loaded(s, 7200)), "unlimited, too high");
        Expect(false, "target", Judge(s => Loaded(s, 2500)), "unlimited, too low");
        Expect(false, "still", Judge(s => s >= 1 ? 4800 : 30), "no drop after the stop");
        Expect(false, "no cpu readings", StressVerdict.Evaluate(Observe(spec, [])), "no readings");
        Expect(true, "limit 5.0% enforced", Judge(s => Loaded(s, 520), _ => 500), "limit enforced");
        Expect(false, "limit not enforced", Judge(s => Loaded(s, 3200), _ => 500), "limit ignored");
        Expect(false, "not reaching", Judge(s => Loaded(s, 20), _ => 500), "limit but no load");
        // A limit above the target does not change the unlimited rule.
        Expect(true, "target", Judge(s => Loaded(s, 5000), _ => 6000), "limit above target");
        Expect(true, "target 80.0%", Judge(s => Loaded(s, 8000), other: spec with { Percent = 80 }), "80% target");
        Console.WriteLine("PASS stress CPU verdict judges targets, limits and the drop after the stop");
    }

    private static void CheckMemoryVerdicts()
    {
        var spec = new StressSpec(StressKind.Memory, "a", 15, Mib: 256);
        StressOutcome Judge(Func<int, double> commit, Func<int, double?>? peak = null, StressObservedLimits? limits = null) =>
            StressVerdict.Evaluate(Observe(spec, Seconds(spec).Select(s => Mem(s, commit(s), peak?.Invoke(s))), limits: limits));
        double Held(int s, double top) => s is >= 2 and <= 16 ? top : 100;
        Expect(true, "commit +256 MiB", Judge(s => Held(s, 356), s => s >= 2 ? 356 : 100), "grows and releases");
        Expect(true, "commit", Judge(s => Held(s, 310)), "81% is enough");
        Expect(false, "grew", Judge(s => Held(s, 150)), "too little growth");
        Expect(false, "peak", Judge(s => Held(s, 356), s => 120), "job peak did not move");
        Expect(false, "still", Judge(s => s >= 2 ? 356 : 100), "never released");
        Expect(false, "from before", StressVerdict.Evaluate(Observe(spec, [Mem(3, 400)])), "no baseline");
        var limit = new StressObservedLimits(MemoryBytes: 200UL << 20);
        Expect(true, "limit 200 MiB enforced", Judge(s => Held(s, 199), limits: limit), "limit holds");
        Expect(false, "limit not enforced", Judge(s => Held(s, 356), limits: limit), "limit ignored");
        Expect(false, "short of the limit", Judge(s => Held(s, 110), limits: limit), "limit not reached");
        Console.WriteLine("PASS stress memory verdict judges growth, job peak, limits and release");
    }

    private static void CheckProcessVerdicts()
    {
        var spec = new StressSpec(StressKind.Processes, "a", 15, Count: 32);
        StressOutcome Judge(Func<int, int> active, StressObservedLimits? limits = null) =>
            StressVerdict.Evaluate(Observe(spec, [Cpu(-1, 0)], Seconds(spec).Select(s => ((double)s, active(s))), limits));
        int Held(int s, int top) => s is >= 2 and <= 16 ? top : 3;
        Expect(true, "peak 35 active", Judge(s => Held(s, 35)), "all started and gone");
        Expect(true, "peak", Judge(s => Held(s, 32)), "90% is enough");
        Expect(false, "peak 20", Judge(s => Held(s, 20)), "too few");
        Expect(false, "still", Judge(s => s >= 2 ? 35 : 3), "never returned");
        Expect(false, "no process count from before", StressVerdict.Evaluate(Observe(spec, [], [(3, 40)])), "no baseline");
        var limit = new StressObservedLimits(Processes: 16);
        Expect(true, "limit 16 enforced", Judge(s => Held(s, 16), limit), "limit holds");
        Expect(false, "limit not enforced", Judge(s => Held(s, 35), limit), "limit ignored");
        Expect(false, "short of the limit", Judge(s => Held(s, 8), limit), "limit not reached");
        Console.WriteLine("PASS stress process verdict judges counts, limits and the return to baseline");
    }

    private static async Task CheckMonitorAsync()
    {
        var spec = new StressSpec(StressKind.Cpu, "a", 1, Percent: 10);
        var start = Stopwatch.GetTimestamp();
        var history = new[] { new TerminalResourceSample(start - 1000, 100, 1, null) };
        var observation = await StressMonitor.CollectAsync(spec, start, () => history,
            _ => Task.FromResult(TerminalResourceSnapshot.Unsupported), TerminalResourceSnapshot.Unsupported,
            TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(40), CancellationToken.None);
        Check(observation.Samples.Count == 1, "The monitor must merge history by timestamp.");

        // The readings end the monitor and not a time, which a busy computer would use up after the first two.
        using var cancel = new CancellationTokenSource();
        var reads = 0;
        Task<TerminalResourceSnapshot> Read()
        {
            if (++reads == 2) throw new InvalidOperationException("transient");
            if (reads == 3) cancel.Cancel();
            return Task.FromResult(TerminalResourceSnapshot.Unsupported);
        }
        try
        {
            await StressMonitor.CollectAsync(spec, start, () => history, _ => Read(), null, TimeSpan.FromMinutes(2),
                TimeSpan.FromMilliseconds(20), cancel.Token);
            throw new InvalidOperationException("A cancelled monitor must stop.");
        }
        catch (OperationCanceledException) { }
        Check(reads == 3, "The monitor must keep sampling after one failed reading.");
        Console.WriteLine("PASS stress monitor merges readings and stops on cancellation");
    }

    private static void CheckRunnerSmoke()
    {
        var directory = Path.Combine(Path.GetTempPath(), "al-stress-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var before = Process.GetCurrentProcess().HandleCount;
            foreach (var spec in new StressSpec[]
            {
                new(StressKind.Cpu, "smokecpu", 1, Percent: 10, StopDirectory: directory),
                new(StressKind.Memory, "smokemem", 1, Mib: 16, StopDirectory: directory)
            })
            {
                var clock = Stopwatch.StartNew();
                Check(StressRunner.Run(StressArguments.Serialize(spec)) == 0, $"{spec.Kind} helper must exit 0.");
                // Only ends a helper that does not end: other programs can hold the processors of the computer.
                Check(clock.Elapsed < CheckLimits.Hang, $"{spec.Kind} helper took {clock.Elapsed.TotalSeconds:0.0} s for a 1 s run.");
                Check(StressCpuLoad.ActiveWorkers == 0, "CPU workers must be gone.");
            }
            // A stop marker ends a long run at once and is removed by the helper.
            var stopped = new StressSpec(StressKind.Cpu, "smokestop", 60, Percent: 10, StopDirectory: directory);
            StressPaths.RequestStop(stopped);
            var watch = Stopwatch.StartNew();
            Check(StressRunner.Run(StressArguments.Serialize(stopped)) == 0 &&
                watch.Elapsed < TimeSpan.FromSeconds(stopped.Seconds / 2.0), "A stop marker must end the run.");
            Check(Directory.GetFileSystemEntries(directory).Length == 0, "The helper must leave no file behind.");
            Check(StressRunner.Run(["--dev-stress", "cpu", "--percent", "99", "--seconds", "1", "--run", "x"]) == 2, "Invalid arguments exit with 2.");
            Check(Process.GetCurrentProcess().HandleCount - before < 50, "The helper must not leak handles.");
            Directory.Delete(directory, true);
        }
        catch
        {
            Console.WriteLine($"Stress smoke directory kept for inspection: {directory}");
            throw;
        }
        Console.WriteLine("PASS stress helper finishes on time, honours the stop marker and leaves nothing behind");
    }
}
