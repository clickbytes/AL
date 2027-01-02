using AL.Desktop;
using AL.Session.Contracts;

internal static class OutputToolsChecks
{
    internal static void Run()
    {
        CompareCommands();
        Diagnostics();
        Watch();
        var finished = new OutputWatchCondition(new(OutputWatchKind.Finished), Frame(0, ["wait"]), null, 0);
        Check(finished.CheckIdle(true) is null && finished.CheckIdle(false) is null && finished.CheckIdle(null) is null &&
            finished.CheckIdle(true)?.Severity == NoticeSeverity.Information, "only busy to idle reports return, not success");
        Console.WriteLine("PASS marked output comparison, diagnostic locations and terminal watch conditions");
    }

    private static TerminalFrame Frame(long offset, string[] screen, params string[] history) =>
        new(offset, 100, screen.Length, 0, 0, false, false, false,
            screen.Select((text, y) => new TerminalRun(y, 0, text, 0, 0)).ToArray(), history);

    private static void CompareCommands()
    {
        var frame = Frame(17, ["same", "  after", "prompt"], "first", "same", "  before", "second");
        var marks = new TerminalPrompts(17, 9, [5, 8, 11], null, false);
        var pair = OutputRows.Commands(frame, marks) ?? throw new InvalidOperationException("Missing command ranges.");
        Check(pair.Previous.SequenceEqual(["same", "  before"]) && pair.Latest.SequenceEqual(["same", "  after"]),
            "global prompt rows map to loaded history and exclude prompts");
        Check(OutputRows.Commands(frame, marks with { Offset = 16 }) is null &&
            OutputRows.Commands(frame, marks with { Rows = [4, 8, 11] }) is null &&
            OutputRows.Commands(frame, marks with { Rows = [5, 8] }) is null &&
            OutputRows.Commands(frame with { Alternate = true }, marks) is null, "unavailable command boundaries");
        var shortFrame = frame with { History = ["second"] };
        var loaded = Task.Run(() => OutputRows.ReadCommandsAsync(shortFrame, marks,
            (offset, before) => Task.FromResult<TerminalHistoryPage?>(
                new(offset, 9, 5, ["first", "same", "  before"], before != 1)), () => true)).GetAwaiter().GetResult();
        Check(loaded is { } history && history.Previous.SequenceEqual(pair.Previous), "load missing command history");
        var evicted = Task.Run(() => OutputRows.ReadCommandsAsync(shortFrame, marks,
            (offset, _) => Task.FromResult<TerminalHistoryPage?>(TerminalHistoryPage.Expired(offset)), () => true))
            .GetAwaiter().GetResult();
        Check(evicted is null, "an expired history page cannot be mixed into the snapshot");

        var active = true;
        var discarded = Task.Run(() => OutputRows.ReadCommandsAsync(shortFrame, marks,
            (offset, _) =>
            {
                active = false;
                return Task.FromResult<TerminalHistoryPage?>(new(offset, 9, 5, ["first", "same", "  before"], false));
            }, () => active)).GetAwaiter().GetResult();
        Check(discarded is null, "opt-out while reading a page discards its output");
        var large = Frame(18, ["now"], Enumerable.Range(1, OutputRows.Limit + 5).Select(n => $"row {n}").ToArray());
        var recent = OutputRows.Recent(large);
        Check(recent.Length == OutputRows.Limit && recent[0] == "row 7" && recent[^1] == "now",
            "pane comparisons keep only the latest 500 loaded rows");
        var wrapped = OutputRows.Commands(Frame(19, ["A", "wrapped", "line", "B", "changed", "C"]),
            new TerminalPrompts(19, 0, [0, 3, 5], null, false));
        Check(wrapped is { } rows && rows.Previous.SequenceEqual(["wrapped", "line"]) &&
            rows.Latest.SequenceEqual(["changed"]), "keep physical wrapped rows and omit the prompts");

        var diff = OutputDifference.Compare(pair.Previous, pair.Latest);
        Check(diff is { Added: 1, Removed: 1 } && diff.Text.Contains("-   before") && diff.Text.Contains("+   after"),
            "line replacement with original indentation");
        Check(OutputDifference.Compare(["a", "b", "c"], ["x", "a", "c", "z"]) is { Added: 2, Removed: 1 },
            "aligned common lines");
        Check(OutputDifference.Compare([], []) is { Removed: 0, Added: 0 }, "empty comparison");
        Check(OutputDifference.Compare(["x", "x"], ["x"]) is { Removed: 1, Added: 0 }, "repeated lines");
    }

    private static void Diagnostics()
    {
        var frame = Frame(1,
        [
            @"C:\work\App.cs(7,3): error CS0103: Missing name",
            "src/test.ts:6:2 - warning TS9021: Check this",
            "error[E0080]: Evaluation failed",
            "  --> src/lib.rs:3:8",
            @"C:\work\App.cs(7,3): error CS0103: Missing name",
            "other.cs:5: no error here",
            "https://example.org/a.cs:42: error should not be a path",
            "hidden.cs:9: error inside an explicit hyperlink"
        ]);
        var hits = TerminalLocations.Visible(frame, [new(7, 0, 6, "https://example.org/")], 0);
        var found = OutputDiagnostics.Collect(frame, hits);
        Check(found.Count == 3 && found[0].Location == new TerminalLocation(@"C:\work\App.cs", 7, 3) &&
            found[1].Message.StartsWith("warning TS", StringComparison.Ordinal) &&
            found[2].Location == new TerminalLocation("src/lib.rs", 3, 8) &&
            found[2].Message.StartsWith("error[E", StringComparison.Ordinal), "diagnostic severity, order, deduplication and link precedence");
        var spaced = Frame(2,
        [
            @"C:\My Repo\App.cs(7,3): error CS0103: Missing name",
            @"\\host\My Share\App.cs(7,3): error CS0103: Network path",
            @"C:\Not Linked\App.cs(7,3): error CS0103: Partly linked name"
        ]);
        var spacedHits = TerminalLocations.Visible(spaced, [new(2, 0, 5, "https://example.org/")], 0);
        var locations = OutputDiagnostics.Collect(spaced, spacedHits);
        Check(locations.Count == 1 && locations[0].Location == new TerminalLocation(@"C:\My Repo\App.cs", 7, 3),
            "anchored drive path with spaces, rejected UNC suffix and program link");
    }

    private static void Watch()
    {
        var frame = Frame(7, ["ready", "waiting"]);
        var literal = new OutputWatchCondition(new(OutputWatchKind.Literal, "ready"), frame, null, 0);
        Check(literal.Check(frame, null, default) is null &&
            literal.Check(Frame(8, ["waiting", "READY"], "ready"), null, default) is null, "old and case-different text");
        Check(literal.Check(Frame(9, ["ready", "ready"]), null, default) is not null, "new occurrence");
        var scroll = new OutputWatchCondition(new(OutputWatchKind.Literal, "ready"), frame, null, 0);
        Check(scroll.Check(Frame(8, ["waiting", "ready"]), null, default) is not null,
            "a new match replaces one scrolled out of the viewport");
        var moved = new OutputWatchCondition(new(OutputWatchKind.Literal, "waiting"), frame, null, 0);
        Check(moved.Check(Frame(8, ["waiting", "next"]), null, default) is null,
            "an unchanged match scrolling up is not new");
        var resized = Frame(8, ["ready", "ready"]) with { Changes = [new(8, [], 100, 2)] };
        var reflow = new OutputWatchCondition(new(OutputWatchKind.Literal, "ready"), frame, null, 0);
        Check(reflow.Check(resized, null, default) is null && reflow.Check(resized with { Offset = 9 }, null, default) is null,
            "resize-only snapshots rebase the text watch");
        var silentResize = new OutputWatchCondition(new(OutputWatchKind.Quiet, Seconds: 5), frame, null, 0);
        Check(silentResize.Check(resized, null, TimeSpan.FromSeconds(5)) is not null, "resize does not count as output");

        var quiet = new OutputWatchCondition(new(OutputWatchKind.Quiet, Seconds: 5), frame, null, 0);
        Check(quiet.Check(null, null, TimeSpan.FromSeconds(8)) is null, "unknown output is not silence");
        var changed = frame with { Offset = 12 };
        Check(quiet.Check(changed, null, TimeSpan.FromSeconds(8)) is null &&
            quiet.Check(changed, null, TimeSpan.FromSeconds(12)) is null &&
            quiet.Check(changed, null, TimeSpan.FromSeconds(13)) is not null, "quiet timer restarts with output");

        var status = new AgentStatus(AgentDisplayState.Waiting, null, null, 2);
        var waiting = new OutputWatchCondition(new(OutputWatchKind.Waiting), frame, status, 1);
        Check(waiting.Check(frame, status, default) is null &&
            waiting.Check(frame, status with { ChangedUtcTicks = 3 }, default) is not null, "only new waiting reports");
        var failed = new OutputWatchCondition(new(OutputWatchKind.Failed), frame, null, 1);
        Check(failed.Check(frame, status with { State = AgentDisplayState.Failed, ChangedUtcTicks = 1 }, default) is null,
            "a delayed pre-watch failure report must not trigger the watch");
        Check(failed.Check(frame, status, default) is null &&
            failed.Check(frame, status with { State = AgentDisplayState.Failed }, default)?.Severity == NoticeSeverity.Failure,
            "reported failure");
        var end = new SessionEnd(Guid.NewGuid(), "cmd", SessionEndReason.Exited, 1, 2000, null);
        var finished = new OutputWatchCondition(new(OutputWatchKind.Finished), frame, null, 0);
        Check(finished.End(null).Severity == NoticeSeverity.Warning &&
            failed.End(end).Severity == NoticeSeverity.Failure &&
            finished.End(end with { ExitCode = 0 }).Severity == NoticeSeverity.Success, "unknown, failed and successful exit");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Output tools check failed for " + label);
    }
}
