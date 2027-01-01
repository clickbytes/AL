using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using AL.Session.Contracts;
using AL.Terminal;

/// <summary>The answers, the program states, the input modes and the synchronized output of the terminal.</summary>
internal static class SignalChecks
{
    private const string Query = "\e]7501;?\e\\";

    internal static async Task RunAsync()
    {
        CheckReports();
        CheckModes();
        CheckAnswerPolicy();
        CheckSynchronizedOutput();
        CheckLinks();
        await CheckAnswersAsync();
        await CheckDeafProgramAsync();
        await CheckSessionReportsAsync();
        await CheckEndedProgramAsync();
        CheckTypedAhead();
        await CheckSentLineAsync();
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private static void Feed(TerminalScreen screen, string text) => screen.Feed(Encoding.UTF8.GetBytes(text));

    private static void Report(TerminalScreen screen, string report) => Feed(screen, $"\e]7501;{report}\e\\");

    private static string Text(TerminalFrame frame) => string.Concat(frame.Runs.Select(run => run.Text));

    private static void CheckAnswerPolicy()
    {
        using var screen = new TerminalScreen(80, 24);
        string Ask(string query)
        {
            Feed(screen, query);
            return string.Concat(screen.TakeAnswers().Select(Encoding.ASCII.GetString));
        }
        var device = Ask("\e[c");
        Check(device.StartsWith("\e[?61;", StringComparison.Ordinal) && !device.TrimEnd('c').Split(';').Contains("4"),
            "no image support in " + device[1..]);
        Check(Ask("\e[5n") == "\e[0n" && Ask("\e[6n") == "\e[1;1R" && Ask("\e[18t") == "\e[8;24;80t" &&
            Ask("\e[?2026$p") == "\e[?2026;2$y" && Ask(Query) == Query, "true answers");
        Check(Ask("\e[?2048$p\e[?1004$p\e[?25$p") == "\e[?2048;0$y\e[?1004;0$y\e[?25;1$y", "only the modes that AL supports");
        Check(Ask("\e[>31u\e[?u") == "\e[?1u" && screen.ReadSignals().Input.Keyboard == 1, "only disambiguated keys");
        foreach (var query in new[] { "\e]10;?\e\\", "\e]11;?\e\\", "\e]4;1;?\e\\", "\e]52;c;?\e\\", "\e[14t", "\e[16t",
            "\e_Gi=31,s=1,v=1,a=q,t=d,f=24;AAAA\e\\", "\e]2;typed\e\\\e[21t", "\e[>q", "\eP+q544e\e\\" })
            Check(Ask(query).Length == 0, "no answer to " + query.Replace('\e', '^'));
    }

    private static void CheckReports()
    {
        using var screen = new TerminalScreen(30, 5);
        foreach (var value in "\e]7501;state=working:app=claude:progress=10\e\\"u8) screen.Feed([value]);
        Check(screen.Program is { State: ProgramState.Working, App: "claude", Progress: 10, Block: null },
            "a report split across reads");
        var since = screen.Program!.ChangedUtcTicks;
        Thread.Sleep(20);
        Report(screen, "state=working:app=claude:progress=60");
        Check(screen.Program is { Progress: 60 } moved && moved.ChangedUtcTicks == since, "progress keeps the change time");
        Report(screen, "state=working:app=claude:progress=250");
        Check(screen.Program is { State: ProgramState.Working, Progress: null }, "progress outside 0..100");

        var before = screen.Program;
        Report(screen, "state=sleeping");
        Report(screen, "nonsense");
        Report(screen, "state=error:message=" + new string('A', 100_000));
        Check(screen.Program == before, "malformed and oversized reports change nothing");

        Report(screen, "state=clear");
        Check(screen.Program is null, "clear removes every report");
        Report(screen, "state=idle:id=a");
        Check(screen.Program is { State: ProgramState.Idle }, "idle");
        Report(screen, "state=done:id=b");
        Check(screen.Program is { State: ProgramState.Done }, "done before idle");
        Report(screen, "state=working:id=c");
        Check(screen.Program is { State: ProgramState.Working }, "working before done");
        since = screen.Program!.ChangedUtcTicks;
        Thread.Sleep(20);
        Report(screen, "state=error:id=d");
        Check(screen.Program is { State: ProgramState.Error } failed && failed.ChangedUtcTicks > since,
            "error before working, with a new change time");
        Report(screen, "state=blocked:kind=permission:id=e");
        Check(screen.Program is { State: ProgramState.Blocked, Block: ProgramBlock.Permission }, "blocked first");
        Report(screen, "state=clear:id=e");
        Check(screen.Program is { State: ProgramState.Error }, "clear of one id");

        foreach (var app in new[] { "two words", new string('a', 33), "zażółć", "a/b" })
        {
            Report(screen, "state=clear");
            Report(screen, "state=working:app=" + app);
            Check(screen.Program is null or { App: null }, "app name filter: " + app);
        }
        Report(screen, "state=working:app=Codex_1.2-x");
        Check(screen.Program is { App: "Codex_1.2-x" }, "plain app name");

        Report(screen, "state=clear");
        Report(screen, "state=working");
        Feed(screen, "\e]133;A\e\\");
        Check(screen.Program is null, "a new prompt removes a working report");
        Report(screen, "state=working");
        screen.ProgramExited();
        Check(screen.Program is null or { State: ProgramState.Done or ProgramState.Error },
            "an ended process is not working");
        Console.WriteLine("PASS program reports: split, malformed, priority, change time, app name, clear and prompt");
    }

    private static void CheckModes()
    {
        using var screen = new TerminalScreen(30, 5);
        Check(screen.ReadSignals() is { Input: { Keyboard: 0, Mouse: TerminalMouse.None, SgrMouse: false }, Links: null },
            "default modes");
        Feed(screen, "\e[>5u\e[?u");
        Check(screen.ReadSignals().Input.Keyboard == 1 &&
            screen.TakeAnswers().Select(Encoding.ASCII.GetString).SequenceEqual(["\e[?1u"]), "kitty flags 5 give 1");
        foreach (var (mode, mouse) in new[] { (1000, TerminalMouse.Buttons), (1002, TerminalMouse.Drag),
            (1003, TerminalMouse.Motion) })
        {
            Feed(screen, $"\e[?{mode}h");
            Check(screen.ReadSignals().Input.Mouse == mouse, "mouse " + mode);
            Feed(screen, $"\e[?{mode}l");
            Check(screen.ReadSignals().Input.Mouse == TerminalMouse.None, "mouse off " + mode);
        }
        Feed(screen, "\e[?1006h");
        Check(screen.ReadSignals().Input.SgrMouse, "SGR mouse");
        Feed(screen, "\e[?9001h");
        Check(screen.ReadSignals().Input.WindowsKeys, "Windows key events");
        Console.WriteLine("PASS input modes: kitty flags, mouse reporting and SGR mouse");
    }

    private static void CheckSynchronizedOutput()
    {
        using var screen = new TerminalScreen(30, 5, updateLimit: TimeSpan.FromMinutes(1));
        Feed(screen, "OLD");
        var old = screen.Snapshot(-1);
        // The opening sequence arrives in two reads and the update follows in the second.
        Feed(screen, "\e[?20");
        Feed(screen, "26h\e[H\e[2JHALF");
        var held = screen.Snapshot(old.Offset);
        Check(Text(held).Contains("OLD") && !Text(held).Contains("HALF") && held.Offset == screen.VisibleOffset &&
            held.Offset < screen.Offset && !held.Gap, "the last complete frame while an update is open");
        Check(screen.Snapshot(held.Offset) is { Gap: false, Changes: [] }, "nothing new during an update");
        Feed(screen, " DONE\e[?2026l");
        var done = screen.Snapshot(held.Offset);
        Check(Text(done).Contains("HALF DONE") && done.Offset == screen.Offset && !done.Gap &&
            done.Changes!.Sum(change => change.Bytes.Length) == done.Offset - held.Offset, "no change is lost");

        // One read that ends an update and opens the next shows the finished one.
        Feed(screen, "\e[?2026h\e[H\e[2JFIRST\e[?2026l\e[?2026h\e[H\e[2JSECOND");
        var between = screen.Snapshot(done.Offset);
        Check(Text(between).Contains("FIRST") && !between.Gap && between.Changes!.Length > 0, "finished update");
        Feed(screen, "\e[?2026l");
        Check(Text(screen.Snapshot(-1)).Contains("SECOND"), "next update");

        Feed(screen, "\e[?2026hX");
        screen.Resize(31, 5);
        Check(screen.VisibleOffset == screen.Offset, "a resize ends the wait");

        using var slow = new TerminalScreen(30, 5, updateLimit: TimeSpan.FromMilliseconds(500));
        Feed(slow, "OLD\e[?2026h\e[H\e[2JSTUCK");
        Check(Text(slow.Snapshot(-1)).Contains("OLD"), "held");
        var waited = Stopwatch.StartNew();
        while (!Text(slow.Snapshot(-1)).Contains("STUCK") && waited.Elapsed < CheckLimits.Hang) Thread.Sleep(20);
        Check(Text(slow.Snapshot(-1)).Contains("STUCK") && slow.VisibleOffset == slow.Offset, "time limit");
        Feed(slow, "MORE");
        Check(Text(slow.Snapshot(-1)).Contains("MORE"), "an update that never ends is shown");
        Console.WriteLine("PASS synchronized output: complete frames, continuation, resize and time limit");
    }

    private static void CheckLinks()
    {
        static string Open(string address) => $"\e]8;;{address}\e\\";
        static string Link(string address, string text) => Open(address) + text + Open("");
        static TerminalLink[] Read(TerminalScreen screen) => screen.ReadSignals().Links ?? [];

        using var screen = new TerminalScreen(20, 5, updateLimit: TimeSpan.FromMinutes(1));
        Feed(screen, "plain");
        Check(screen.ReadSignals().Links is null, "a screen without links");
        Feed(screen, "\r\n" + Link("https://a.example/", "ab界c") + " " + Link("https://b.example/", "d") +
            Link("https://c.example/", "e"));
        Check(Read(screen).SequenceEqual([new TerminalLink(1, 0, 5, "https://a.example/"),
            new(1, 6, 1, "https://b.example/"), new(1, 7, 1, "https://c.example/")]), "runs with a wide character");
        Read(screen)[0] = null!;
        Check(Read(screen)[0] is not null, "each reader gets its own array");

        Feed(screen, "\e[H\e[2J" + Link("file:///x", new string('w', 23)));
        Check(Read(screen).SequenceEqual([new TerminalLink(0, 0, 20, "file:///x"), new(1, 0, 3, "file:///x")]),
            "a wrapped link has a run for each row, with the address as sent");

        var longest = "https://a.example/" + new string('a', ScreenLinks.AddressLimit - 18);
        Feed(screen, "\e[H\e[2J" + Link(longest, "x") + " " + Link(longest + "a", "y"));
        Check(Read(screen).SequenceEqual([new TerminalLink(0, 0, 1, longest)]), "address limit");

        Feed(screen, "\e[H\e[2J" + Link("https://old.example/", "old"));
        Feed(screen, "\e[?2026h\e[H\e[2J  " + Link("https://new.example/", "new"));
        Check(Read(screen).SequenceEqual([new TerminalLink(0, 0, 3, "https://old.example/")]),
            "a held frame keeps its links");
        Feed(screen, "\e[?2026l");
        Check(Read(screen).SequenceEqual([new TerminalLink(0, 2, 3, "https://new.example/")]), "links after the update");
        screen.Resize(21, 5);
        Check(Read(screen).Length == 1, "links after a resize");
        Feed(screen, "\e[?1049h");
        Check(screen.ReadSignals().Links is null, "the alternate screen has its own links");

        using var many = new TerminalScreen(200, 6);
        for (var i = 0; i < 600; i++) Feed(many, Link($"https://a.example/{i}", "x"));
        Check(Read(many).Length == ScreenLinks.LinkLimit, "link count limit");
        using var heavy = new TerminalScreen(200, 6);
        for (var i = 0; i < 200; i++) Feed(heavy, Link($"https://a.example/{i:D4}/" + new string('a', 2000), "x"));
        Check(Read(heavy).Sum(link => link.Address.Length) <= ScreenLinks.TotalLimit && Read(heavy).Length > 100,
            "total address limit");
        Console.WriteLine("PASS screen links: runs, wrapping, limits, held frames, resize and alternate screen");
    }

    private static async Task CheckAnswersAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var process = new ScriptedProcess();
        await using var session = new TerminalSession(30, 5, process.Start);
        process.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var write = session.WriteAsync("user", limit.Token);
        await process.Writing.Task.WaitAsync(limit.Token);
        process.Emit("\e]0;injected\a\e[21t" + Query + "after");
        await UntilAsync(() => Text(session.Snapshot(-1)).Contains("after"), limit.Token);
        await Task.Delay(100, limit.Token);
        Check(process.Written.IsEmpty && process.Active == 1, "an answer waits for the running user write");
        process.Release.SetResult();
        await write;
        await UntilAsync(() => process.Written.Count == 2, limit.Token);
        await Task.Delay(100, limit.Token);
        Check(process.Written.SequenceEqual(["user", Query]) && !process.Overlapped,
            "user write, then the answer to the query, and no title report");
        Console.WriteLine("PASS answers follow the running write and never repeat a title");
    }

    private static async Task CheckDeafProgramAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var process = new ScriptedProcess { Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var session = new TerminalSession(30, 5, process.Start);
        for (var i = 0; i < 1000; i++) process.Emit(Query);
        process.Emit("still-read");
        await UntilAsync(() => Text(session.Snapshot(-1)).Contains("still-read"), limit.Token);
        await process.Writing.Task.WaitAsync(limit.Token);
        var stuck = Stopwatch.StartNew();
        // The stuck answer gives the input back, and what waited behind it is dropped.
        await UntilAsync(() => process.Active == 0, limit.Token);
        var answerLimit = stuck.Elapsed;
        await Task.Delay(100, limit.Token);
        Check(process.Attempts == 1, "one time limit for a program that does not read");
        await session.DisposeAsync().AsTask().WaitAsync(limit.Token);
        await CheckDisposalAsync(answerLimit, limit.Token);

        // Far more queries than the program reads stay within the limit.
        using var stop = new CancellationTokenSource();
        var sent = 0;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var responder = new ProgramResponder(async (answer, ct) =>
        {
            await gate.Task.WaitAsync(ct);
            sent += answer.Length;
        }, stop.Token);
        responder.Open();
        for (var i = 0; i < 1000; i++) responder.Add(new byte[100]);
        gate.SetResult();
        await responder.Completion.WaitAsync(limit.Token);
        Check(sent == ProgramResponder.PendingLimit / 100 * 100, "bounded pending answers");
        Console.WriteLine("PASS a program that does not read blocks neither its output nor the disposal");
    }

    // This measures speed: a disposal cancels the pending answer instead of waiting out its limit, which the same run
    // has just measured. The best of three, because a busy computer may hold up any single one.
    private static async Task CheckDisposalAsync(TimeSpan answerLimit, CancellationToken ct)
    {
        var best = TimeSpan.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var process = new ScriptedProcess { Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            var session = new TerminalSession(30, 5, process.Start);
            process.Emit(Query);
            await process.Writing.Task.WaitAsync(ct);
            var clock = Stopwatch.StartNew();
            await session.DisposeAsync().AsTask().WaitAsync(ct);
            if (clock.Elapsed < best) best = clock.Elapsed;
            Check(process.Active == 0 && process.Written.IsEmpty, "disposal cancels a pending answer");
        }
        Check(best < answerLimit * 0.75, $"a disposal waits out the answer: {best} of {answerLimit}");
    }

    private static async Task CheckSessionReportsAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var process = new ScriptedProcess();
        var session = new TerminalSession(30, 5, process.Start);
        ITerminalSession terminal = session;
        process.Emit("\e]7501;state=working\e\\");
        await UntilAsync(() => terminal.ReadProgram() is not null, limit.Token);
        process.Emit("\e[?1002h\e[?2026hHALF");
        await UntilAsync(() => terminal.ReadSignals().Input.Mouse == TerminalMouse.Drag, limit.Token);
        var offset = session.Offset;
        // No more output arrives: the waiting reader wakes when the time of the held frame runs out.
        await session.ChangedAfterAsync(offset).WaitAsync(limit.Token);
        await UntilAsync(() => session.Offset > offset, limit.Token);
        process.HasExited = true;
        Check(terminal.ReadProgram() is null, "no state after the process has exited");
        await session.DisposeAsync();
        Check(terminal.ReadProgram() is null, "a disposed terminal can still be listed");
        Console.WriteLine("PASS session states, modes, the wake after a held frame and no state after exit");
    }

    private static async Task CheckEndedProgramAsync()
    {
        const string marks = "\e[>1u\e[?1003h\e[?1006h\e]7501;state=blocked:kind=permission\e\\";
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        foreach (var (shell, running, idle) in new[] { (1, 2, 1), (2, 3, 2) })
        {
            var process = new ScriptedProcess { ProcessCount = running };
            await using var session = new TerminalSession(30, 5, process.Start, shell);
            process.Emit(marks);
            await UntilAsync(() => session.ReadProgram() is not null, limit.Token);
            Check(session.ReadSignals().Input is { Keyboard: 1, Mouse: TerminalMouse.Motion } &&
                session.ReadProgram() is { State: ProgramState.Blocked }, "a running program keeps what it set");
            process.ProcessCount = null;
            Check(session.ReadSignals().Input.Keyboard == 1, "an unknown process count changes nothing");
            process.ProcessCount = idle;
            Check(session.ReadSignals().Input is { Keyboard: 0, Mouse: TerminalMouse.None, SgrMouse: false } &&
                session.ReadProgram() is null, "nothing stays after the program ended without cleaning up");
            process.ProcessCount = running;
            process.Emit("\e[>1u\e]7501;state=working\e\\");
            await UntilAsync(() => session.ReadProgram() is { State: ProgramState.Working }, limit.Token);
            Check(session.ReadSignals().Input.Keyboard == 1, "the next program can set it again");
            process.Emit("\e]7501;state=done\e\\\e[<u");
            await UntilAsync(() => session.ReadProgram() is { State: ProgramState.Done }, limit.Token);
            process.ProcessCount = idle;
            Check(session.ReadProgram() is { State: ProgramState.Done }, "a finished run stays to be seen");
        }
        await CheckForgetBoundariesAsync(limit.Token);
        var agent = new ScriptedProcess();
        await using var direct = new TerminalSession(30, 5, agent.Start);
        agent.Emit(marks);
        await UntilAsync(() => direct.ReadProgram() is not null, limit.Token);
        Check(direct.ReadSignals().Input.Keyboard == 1, "an agent that is the first process runs without others");
        Console.WriteLine("PASS a program that ended without cleaning up leaves no state, keys or mouse to its shell");
    }

    private static async Task CheckForgetBoundariesAsync(CancellationToken ct)
    {
        var process = new ScriptedProcess { ProcessCount = 2 };
        await using var session = new TerminalSession(30, 5, process.Start, 1);
        process.Emit("\e]7501;state=done\e\\\e[>1u");
        await UntilAsync(() => session.ReadSignals().Input.Keyboard == 1, ct);
        process.ProcessCount = 1;
        Check(session.ReadSignals().Input.Keyboard == 0 && session.ReadProgram() is { State: ProgramState.Done },
            "a finished run stays when only its keyboard mode is forgotten");

        foreach (var (first, second) in new[] { ("\e]0;ti", "tle\a"), ("\e[3", "1m"), ("\eP+q", "00\e\\"), ("\e(", "B") })
        {
            process.ProcessCount = 2;
            process.Emit("\e[2J\e[H\e[>1u" + first);
            await UntilAsync(() => session.ReadSignals().Input.Keyboard == 1, ct);
            process.ProcessCount = 1;
            Check(session.ReadSignals().Input.Keyboard == 1, "nothing is fed inside a sequence");
            process.Emit(second + "X");
            await UntilAsync(() => session.ReadSignals().Input.Keyboard == 0, ct);
            Check(string.Concat(session.Snapshot(-1).Runs.Select(run => run.Text)).Trim() == "X", "a sequence in two reads");
        }

        var boundary = new SequenceBoundary();
        foreach (var value in "ł界😀\e[31m\e]0;a\e\\\e]0;b\a\ePq\a\e\\\e(B\e7"u8.ToArray()) boundary.Follow([value]);
        Check(boundary.Reached, "complete characters and sequences");
        foreach (var open in new[] { "ł"u8[..1].ToArray(), "😀"u8[..3].ToArray(), "\e"u8.ToArray(), "\e[1;"u8.ToArray(),
            "\e]0;ł"u8.ToArray(), "\ePq\a"u8.ToArray(), "\e]0;a\e"u8.ToArray(), "\e#"u8.ToArray() })
        {
            boundary = new();
            boundary.Follow(open);
            Check(!boundary.Reached, "an open character or sequence");
        }
        var steady = new SequenceBoundary();
        steady.Follow("\e]0;a\e[31m"u8);
        steady.Follow("\e[1\u0018"u8);
        Check(steady.Reached, "a new or cancelled sequence ends the one before it");
    }

    // The shell reads a line that was typed ahead only after it has drawn a prompt, and late on a busy computer.
    private static void CheckTypedAhead()
    {
        const string prompt = "\e]133;A\a> ";
        var clock = new ManualClock();
        var lines = new SubmittedLines(clock);
        void Draw() => lines.Follow(System.Text.Encoding.UTF8.GetBytes(prompt));
        bool After(TimeSpan passed)
        {
            clock.Now += passed.Ticks;
            return lines.Answered;
        }
        Draw();
        Check(!lines.Answered && After(SubmittedLines.Settle), "a prompt counts once it has stayed");

        foreach (var typed in new string[][] { ["ping\r", "pause\r"], ["ping\rpause\r"], ["ping\r\npause\r\n"], ["ping\r", "\e[13;5u"] })
        {
            foreach (var line in typed) lines.Send(line);
            Draw();
            Check(!After(SubmittedLines.SettleTypedAhead - TimeSpan.FromMilliseconds(1)),
                "a prompt with a line typed ahead is not idle yet: " + string.Join(" ", typed.Select(Uri.EscapeDataString)));
            Draw();
            Check(!lines.Answered && After(SubmittedLines.Settle), "the prompt after the last line counts as usual");
        }

        lines.Send("\e[13;28;13;1;16;1_\e[13;28;13;0;16;1_");
        Draw();
        Check(After(SubmittedLines.Settle), "the press and the release of Enter are one line");

        lines.Send("set /p answer=\r");
        lines.Send("x\r");
        Draw();
        Check(After(SubmittedLines.SettleTypedAhead), "a line that a program has read does not hold the prompt for ever");
        lines.Send("cls\r");
        Draw();
        Check(After(SubmittedLines.Settle), "a line that a program has read does not count for the next one");
        Console.WriteLine("PASS a prompt with a line typed ahead has to stay longer before the shell counts as idle");
    }

    private sealed class ManualClock : TimeProvider
    {
        internal long Now { get; set; } = 1;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now;
    }

    // A line counts from before its bytes go to the terminal, also when the write then fails.
    private static async Task CheckSentLineAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var process = new ScriptedProcess();
        await using var session = new TerminalSession(30, 5, process.Start, 1);
        process.Emit("\e]133;A\a> ");
        await UntilAsync(() => session.IsIdle == true, limit.Token);
        await session.WriteAsync("not sent", limit.Token);
        Check(session.IsIdle == true, "text without a line end keeps the prompt");

        process.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Writing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var write = session.WriteAsync("run\r", limit.Token);
        await process.Writing.Task.WaitAsync(limit.Token);
        Check(session.IsIdle is null, "a line that is still being written is not idle");
        process.Release.SetException(new IOException("injected"));
        try { await write; }
        catch (IOException) { }
        await Task.Delay(700, limit.Token);
        Check(session.IsIdle is null, "a line whose write failed may still have arrived");
        // As the shell adapters write it: the end of the command, then the next prompt.
        process.Emit("\r\n\e]133;D\a\e]133;A\a> ");
        await UntilAsync(() => session.IsIdle == true, limit.Token);
        Console.WriteLine("PASS a sent line ends idle before it is written, until the next prompt");
    }

    private static async Task UntilAsync(Func<bool> ready, CancellationToken ct)
    {
        while (!ready()) await Task.Delay(5, ct);
    }

    /// <summary>A process whose output the test writes and whose input can stop being read.</summary>
    private sealed class ScriptedProcess : ITerminalProcess
    {
        private readonly BlockingCollection<byte[]> output = [];
        private int active, attempts;
        internal ConcurrentQueue<string> Written { get; } = new();
        internal TaskCompletionSource Writing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource? Release;
        internal int Active => Volatile.Read(ref active);
        internal int Attempts => Volatile.Read(ref attempts);
        internal bool Overlapped { get; private set; }
        public int ProcessId => 1;
        public long StartedUtcTicks => 1;
        public bool HasExited { get; set; }
        public int? ExitCode => null;
        public int? ProcessCount { get; set; } = 1;
        public Task Drain { get; private set; } = Task.CompletedTask;

        internal ITerminalProcess Start(Action<Stream> drain)
        {
            Drain = Task.Factory.StartNew(() => drain(new Output(output)), TaskCreationOptions.LongRunning);
            return this;
        }

        internal void Emit(string text) => output.Add(Encoding.UTF8.GetBytes(text));

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct)
        {
            Interlocked.Increment(ref attempts);
            if (Interlocked.Increment(ref active) != 1) Overlapped = true;
            try
            {
                Writing.TrySetResult();
                if (Release is { } release) await release.Task.WaitAsync(ct);
                Written.Enqueue(Encoding.UTF8.GetString(bytes.Span));
            }
            finally { Interlocked.Decrement(ref active); }
        }

        public void Resize(int columns, int rows) { }
        public Task StopProgramsAsync(CancellationToken ct)
        {
            HasExited = true;
            return Task.CompletedTask;
        }
        public bool TrySetLimits(TerminalJobLimits limits) => false;
        public TerminalResourceSnapshot ReadResources(bool available) => TerminalResourceSnapshot.Unsupported;

        public async ValueTask DisposeAsync()
        {
            output.CompleteAdding();
            await Drain;
        }

        private sealed class Output(BlockingCollection<byte[]> chunks) : MemoryStream
        {
            public override int Read(Span<byte> buffer)
            {
                if (!chunks.TryTake(out var chunk, Timeout.Infinite)) return 0;
                chunk.CopyTo(buffer);
                return chunk.Length;
            }
        }
    }
}
