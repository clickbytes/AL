using System.Text;
using System.Text.RegularExpressions;
using AL.Desktop;
using AL.Session.Contracts;

internal static class BenchChecks
{
    internal static void Run()
    {
        CheckPercentiles();
        CheckTrend();
        CheckThresholds();
        CheckScreenText();
        CheckShellCommands();
        CheckData();
        CheckReport();
        CheckStore();
        Console.WriteLine("PASS benchmark statistics, thresholds, data, report and store");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckPercentiles()
    {
        var values = Enumerable.Range(1, 100).Select(value => (double)value).Reverse().ToArray();
        Require(BenchStats.Percentile(values, 50) == 50, "p50 of 1..100 must be 50.");
        Require(BenchStats.Percentile(values, 95) == 95, "p95 of 1..100 must be 95.");
        Require(BenchStats.Percentile(values, 99) == 99, "p99 of 1..100 must be 99.");
        Require(BenchStats.Percentile(values, 100) == 100 && BenchStats.Percentile(values, 0) == 1, "p0 and p100 are the extremes.");
        Require(BenchStats.Percentile([], 95) == 0, "An empty series has percentile 0.");
        Require(BenchStats.Percentile([7], 99) == 7, "A single value is every percentile.");
        var summary = BenchStats.Summarize([4, 1, 3, 2]);
        Require(summary is { Count: 4, Min: 1, Max: 4, Median: 2, Mean: 2.5 }, "Summary of 1..4 is wrong.");
        Require(BenchStats.Summarize([]).Count == 0, "An empty summary has no samples.");
    }

    private static void CheckTrend()
    {
        var slope = BenchStats.SlopePerMinute([(0, 100), (30, 105), (60, 110)]);
        Require(slope is { } rate && Math.Abs(rate - 10) < 1e-9, "Slope of 10 per minute expected.");
        Require(BenchStats.SlopePerMinute([(1, 5)]) is null, "One sample has no trend.");
        Require(BenchStats.SlopePerMinute([(2, 5), (2, 9)]) is null, "Samples at one instant have no trend.");
        var flat = BenchStats.SlopePerMinute([(0, 7), (10, 7), (20, 7)]);
        Require(flat is { } zero && Math.Abs(zero) < 1e-9, "A flat series has slope 0.");
    }

    private static void CheckThresholds()
    {
        Require(BenchMetrics.Judge(50, 50, 100) == BenchStatus.Pass, "Equal to the pass limit passes.");
        Require(BenchMetrics.Judge(50.1, 50, 100) == BenchStatus.Warn, "Above pass, up to warn, warns.");
        Require(BenchMetrics.Judge(100, 50, 100) == BenchStatus.Warn, "Equal to the warn limit warns.");
        Require(BenchMetrics.Judge(100.1, 50, 100) == BenchStatus.Fail, "Above warn fails.");
        Require(BenchMetrics.Judge(double.NaN, 50, 100) == BenchStatus.Info, "Not available stays informational.");
        var echo = BenchMetrics.Lower("Typing", "Echo p95", 75, "ms", BenchThresholds.EchoP95Pass, BenchThresholds.EchoP95Warn);
        Require(echo is { Status: BenchStatus.Warn, Threshold: 50 }, "Echo 75 ms must warn against 50 ms.");
        var missing = BenchMetrics.NotAvailable("Buffer", "Scroll", "private");
        Require(BenchMetrics.IsNotAvailable(missing) && BenchMetrics.Reason(missing) == "private" && missing.Status == BenchStatus.Info,
            "A not-available metric keeps its reason.");
        Require(BenchMetrics.Reason(BenchMetrics.Info("A", "B", 1, "ms")) == "", "A measured metric has no reason.");
        var stalls = UiHeartbeat.Metrics([1, 2, 3, 80, 4], "UI", "UI delay");
        Require(stalls.Single(metric => metric.Name.Contains("stalls")).Value == 1, "One delay above 50 ms is one stall.");
        Require(stalls.Single(metric => metric.Name.EndsWith("max")).Status == BenchStatus.Pass, "80 ms is within the 100 ms limit.");
        Require(UiHeartbeat.Metrics([], "UI", "UI delay").Single().Status == BenchStatus.Info, "No samples is not available.");
    }

    private static TerminalFrame Frame(int columns, int cursorColumn, int cursorRow, params TerminalRun[] runs) =>
        new(1, columns, 10, cursorColumn, cursorRow, true, false, false, runs, []);

    private static void CheckScreenText()
    {
        var marker = "AL-BENCH-DONE-1234";
        var whole = Frame(40, 0, 0, new TerminalRun(2, 0, "output " + marker, 7, 0), new TerminalRun(3, 0, "PS> ", 7, 0));
        Require(ScreenText.Contains(whole, marker), "A marker inside one run is found.");
        var wrapped = Frame(10, 0, 0, new TerminalRun(1, 0, "AL-BENCH-D", 7, 0), new TerminalRun(2, 0, "ONE-1234", 7, 0));
        Require(ScreenText.Contains(wrapped, marker), "A marker wrapped over two rows is found.");
        var typed = Frame(40, 0, 0, new TerminalRun(1, 0, "echo ('AL-RT-ab'+'-01')", 7, 0));
        Require(!ScreenText.Contains(typed, "AL-RT-ab-01"), "The typed command must not look like its output.");
        Require(ScreenText.Contains(Frame(40, 0, 0, new TerminalRun(1, 0, "AL-RT-ab-01", 7, 0)), "AL-RT-ab-01"), "The output is found.");
        Require(!ScreenText.Contains(Frame(40, 0, 0), marker), "An empty screen has no marker.");
        Require(ScreenText.CursorIndex(Frame(80, 5, 2)) == 165, "Cursor index is row * columns + column.");
    }

    private static void CheckShellCommands()
    {
        var echo = BenchShellCommands.Echo(DevShell.PowerShell, "AL-RT-ab12", "-01");
        Require(echo == "echo ('AL-RT-ab12'+'-01')\r", "PowerShell echo joins two literals.");
        Require(!echo.Contains("AL-RT-ab12-01"), "PowerShell echo must not contain the marker.");
        var cmd = BenchShellCommands.Echo(DevShell.Cmd, "AL-RT-ab12", "-01");
        Require(cmd == "echo AL-RT-ab12^-01\r" && !cmd.Contains("AL-RT-ab12-01"), "cmd echo escapes the suffix.");
        Require(BenchShellCommands.PrintFile(DevShell.PowerShell, @"F:\a b\it's.txt") == "Get-Content -LiteralPath 'F:\\a b\\it''s.txt'\r",
            "PowerShell doubles single quotes.");
        Require(BenchShellCommands.PrintFile(DevShell.Cmd, @"F:\a b\x.txt") == "type \"F:\\a b\\x.txt\"\r", "cmd quotes the path.");
        Require(BenchShellCommands.Supports(DevShell.PowerShell) && BenchShellCommands.Supports(DevShell.Cmd) &&
            !BenchShellCommands.Supports(DevShell.Ssh) && !BenchShellCommands.Supports(DevShell.Other), "Only PowerShell and cmd are supported.");
    }

    private static string Scratch(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), $"al-bench-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CheckData()
    {
        var directory = Scratch("data");
        var runId = Guid.NewGuid();
        var marker = BenchData.Marker(runId);
        Require(marker == "AL-BENCH-DONE-" + runId.ToString("D"), "The marker is AL-BENCH-DONE-<runId>.");
        foreach (var kind in Enum.GetValues<BenchDataKind>())
        {
            var target = BenchData.TargetBytes(BenchProfile.Quick, kind) / 8;
            var file = BenchData.Generate(directory, kind + ".txt", kind, target, marker, withBom: kind == BenchDataKind.Unicode);
            var bytes = File.ReadAllBytes(file.Path);
            Require(bytes.Length == file.Bytes && file.Bytes >= target, $"{kind}: size must reach the target.");
            var text = new UTF8Encoding(false).GetString(bytes).TrimStart('\ufeff');
            var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Require(lines.Length == file.Lines, $"{kind}: line count must match the file.");
            Require(lines[^1] == marker && text.EndsWith(marker + "\r\n", StringComparison.Ordinal), $"{kind}: the file must end with the marker.");
            Require(text.IndexOf(marker, StringComparison.Ordinal) == text.LastIndexOf(marker, StringComparison.Ordinal), $"{kind}: the marker appears once.");
            var visible = lines.Select(line => Regex.Replace(line, "\u001b\\[[0-9;]*m", "")).ToArray();
            Require(visible.All(line => line.Length <= BenchData.MaxColumns), $"{kind}: lines must fit {BenchData.MaxColumns} columns.");
            Require(kind == BenchDataKind.Ansi == text.Contains('\u001b'), $"{kind}: only the ANSI file has escapes.");
            Require(kind == BenchDataKind.Unicode == text.Any(character => character > 127), $"{kind}: only the Unicode file has wide text.");
            Require(kind != BenchDataKind.Unicode || (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF), "The Unicode file keeps its BOM.");
        }
        var plain = BenchData.Generate(directory, "again.txt", BenchDataKind.Plain, 4096, marker, false);
        var again = BenchData.Generate(directory, "again2.txt", BenchDataKind.Plain, 4096, marker, false);
        Require(File.ReadAllBytes(plain.Path).AsSpan().SequenceEqual(File.ReadAllBytes(again.Path)), "Generation is deterministic.");
        Require(BenchData.TargetBytes(BenchProfile.Standard, BenchDataKind.Plain) > BenchData.TargetBytes(BenchProfile.Quick, BenchDataKind.Plain),
            "Larger profiles print more data.");
        Directory.Delete(directory, true);
    }

    private static BenchResult Result(Guid runId, string shell, double echo, int minute = 3) => new(runId, "PowerShell 7 · PID 42", shell,
        BenchProfile.Standard, new DateTimeOffset(2026, 12, 20, 14, minute, 11, TimeSpan.Zero), TimeSpan.FromSeconds(31.25),
    [
        BenchMetrics.Lower("Typing", "Echo p95", echo, "ms", BenchThresholds.EchoP95Pass, BenchThresholds.EchoP95Warn),
        BenchMetrics.Info("Output", "Plain text lines/s", 12345.678, "lines/s"),
        BenchMetrics.NotAvailable("Buffer", "Scroll back in view", "the scroll position is private to TerminalView; " +
            "a history page read is measured instead and this text is long enough to wrap onto a second line of the report")
    ]);

    private static void CheckReport()
    {
        var previous = Result(Guid.NewGuid(), "powershell", 40);
        var current = Result(Guid.NewGuid(), "pwsh", 60);
        var text = BenchReport.Format([current, new BenchResult(Guid.NewGuid(), "SSH · PID 7", "ssh", BenchProfile.Quick,
            DateTimeOffset.Now, TimeSpan.Zero, [], "a remote (SSH) terminal cannot read the local test files")], [previous]);
        var lines = text.Split('\n');
        Require(lines.All(line => line.Length <= 100), "Report lines must fit 100 columns: " + lines.FirstOrDefault(line => line.Length > 100));
        Require(text.All(character => character is '\n' or (>= ' ' and <= '~')), "The report is ASCII without control characters.");
        var row = lines.Single(line => line.Contains("Echo p95"));
        Require(row.Contains("WARN") && row.Contains("+20") && row.Contains("+50.0%"), "The change against the previous run is shown: " + row);
        Require(lines.Single(line => line.Contains("Plain text lines/s")).Contains("12346"), "Large values are rounded.");
        Require(text.Contains("Not available:") && Regex.Replace(text, @"\s+", " ").Contains("Buffer / Scroll back in view: the scroll position is private to TerminalView; a history page read"),
            "The reason of a not-available metric is shown.");
        Require(text.Contains("Skipped: a remote (SSH) terminal"), "A skipped result shows its reason.");
        Require(text.Contains("Terminal: PowerShell 7 - PID 42"), "Non-ASCII separators are replaced.");
        Require(text.Contains("1 PASS") == false && text.Contains("1 WARN") && text.Contains("1 n/a"), "The summary counts statuses.");
        var alone = BenchReport.Format([current], null);
        Require(alone.Contains("no earlier run") && !alone.Contains("+20"), "Without a previous run there is no change.");
        var otherProfile = BenchReport.Format([current], [previous with { Profile = BenchProfile.Soak }]);
        Require(otherProfile.Contains("no earlier run"), "A run of another profile is not compared.");
        Require(BenchReport.Format([], null).Contains("No benchmark results"), "An empty report says so.");
        Require(BenchReport.Clean("a\u001b[31mb\tc\u00e9") == "a [31mb c?" , "Control characters never reach the report: " + BenchReport.Clean("a\u001b[31mb\tc\u00e9"));
    }

    private static void CheckStore()
    {
        var directory = Scratch("store");
        var original = Environment.GetEnvironmentVariable(DevMode.DirectoryVariable);
        Environment.SetEnvironmentVariable(DevMode.DirectoryVariable, directory);
        try
        {
            Require(BenchStore.LoadPrevious("powershell") is null, "No runs yet means no previous.");
            var first = Result(Guid.NewGuid(), "powershell", 40);
            var firstPath = BenchStore.Save([first]);
            Require(File.Exists(firstPath) && Path.GetDirectoryName(firstPath) == Path.Combine(directory, "bench") &&
                Regex.IsMatch(Path.GetFileName(firstPath), @"^\d{8}-\d{6}-[0-9a-f]{8}\.json$"), "The file name is <time>-<runId8>.json: " + firstPath);
            var loaded = BenchStore.LoadPrevious("pwsh") ?? throw new InvalidOperationException("The saved run was not loaded.");
            Require(loaded.Count == 1 && loaded[0].RunId == first.RunId && loaded[0].Profile == first.Profile &&
                loaded[0].Started == first.Started && loaded[0].Elapsed == first.Elapsed && loaded[0].Terminal == first.Terminal,
                "The run must round-trip.");
            Require(loaded[0].Metrics.Count == 3 && loaded[0].Metrics[0] == first.Metrics[0] && BenchMetrics.IsNotAvailable(loaded[0].Metrics[2]) &&
                BenchMetrics.Reason(loaded[0].Metrics[2]) == BenchMetrics.Reason(first.Metrics[2]), "Metrics, including not-available ones, must round-trip.");
            Require(BenchStore.LoadPrevious("cmd") is null && BenchStore.LoadPrevious("ssh") is null, "Another shell kind has no previous.");

            var second = Result(Guid.NewGuid(), "powershell", 55, minute: 9);
            BenchStore.Save([second, new BenchResult(Guid.NewGuid(), "cmd", "cmd", BenchProfile.Quick, DateTimeOffset.Now, TimeSpan.Zero, [], "skip")]);
            var newest = BenchStore.LoadPrevious("powershell")!;
            Require(newest.Count == 2 && newest[0].RunId == second.RunId && newest[1].RunId == first.RunId, "The newest run comes first and skipped results are left out.");

            File.WriteAllText(Path.Combine(directory, "bench", "99991231-235959-deadbeef.json"), "{ not json");
            File.WriteAllText(Path.Combine(directory, "bench", "99991231-235958-deadbeee.json"), "{\"Version\":1,\"Results\":[null,{\"RunId\":\"x\"}]}");
            File.WriteAllBytes(Path.Combine(directory, "bench", "99991231-235957-deadbeed.json"), [0, 1, 2, 255]);
            Require(BenchStore.LoadPrevious("powershell")!.Count == 2, "Damaged files are ignored.");

            var report = BenchStore.ReportPath(second.RunId);
            Require(report == Path.Combine(directory, "bench", "reports", second.RunId.ToString("D") + ".txt") &&
                Directory.Exists(Path.GetDirectoryName(report)), "The report path is bench\\reports\\<runId>.txt and its folder exists.");
            Require(BenchStore.Save([]).EndsWith(".json", StringComparison.Ordinal), "An empty run still saves.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(DevMode.DirectoryVariable, original);
        }
        Directory.Delete(directory, true);
    }
}
