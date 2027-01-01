using System.Diagnostics;
using System.Globalization;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class TerminalLimitChecks
{
    private static readonly ResourceReading<int> NoCpu = new(ResourceReadingState.Unconfigured, null);
    private static readonly ResourceReading<ulong> NoMemory = new(ResourceReadingState.Unconfigured, null);

    internal static async Task RunAsync()
    {
        CheckChoices();
        CheckTypedValues();
        CheckStoredDefaults();
        CheckReadings();
        await CheckWritesAsync();
        await CheckRemovingBudgetsAsync();
        await CheckOwnLimitsAsync();
        await CheckBudgetAsksHostAsync();
        await CheckLiveBudgetAsync();
        CheckReachedLimits();
        CheckUsageWithoutLimit();
        await CheckGroupSizesAsync();
        Console.WriteLine("PASS terminal limits: choices, typed values, stored defaults and removal");
        Console.WriteLine("PASS a reached limit is told once per terminal until the limit changes");
        Console.WriteLine("PASS a budget without a value leaves agent and extension terminals their limits");
    }

    private static void CheckChoices()
    {
        Check(LimitChoices.Of(TerminalJobLimits.None) == LimitChoice.None);
        Check(LimitChoices.Of(new(500, 1UL << 30, 16)) == LimitChoice.Economical);
        Check(LimitChoices.Of(new(500, null, null)) == LimitChoice.Custom);
        Check(LimitChoices.Describe(TerminalJobLimits.None) == "no limit");
        Check(LimitChoices.Describe(TerminalJobLimits.Economical) ==
            "5 % of the processor, 1 GiB of memory, 16 processes");
        Check(LimitChoices.Describe(new(null, null, 1)) == "1 process");
    }

    private static void CheckTypedValues()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Check(TerminalLimitText.TryReadCpu(" ", out var noCpu) && noCpu is null);
            Check(TerminalLimitText.TryReadCpu("2,5", out var cpu) && cpu == 250);
            Check(!TerminalLimitText.TryReadCpu("41", out _) && !TerminalLimitText.TryReadCpu("none", out _));
            Check(TerminalLimitText.TryReadMemory("", out var noMemory) && noMemory is null);
            Check(TerminalLimitText.TryReadMemory("1,5", out var memory) && memory == 1536UL << 20);
            // A value between two pages is rounded to one, and still shows as it was typed.
            Check(TerminalLimitText.TryReadMemory("1.3", out var rounded) && rounded % 4096 == 0 &&
                TerminalLimitText.FormatMemory(rounded) == "1.3");
            Check(TerminalLimitText.TryReadMemory("0.0625", out var least) &&
                least == TerminalJobLimits.MinMemoryBytes && TerminalLimitText.FormatMemory(least) == "0.0625");
            foreach (var refused in new[] { "0.06", "1025", "-1", "1 GiB" })
                Check(!TerminalLimitText.TryReadMemory(refused, out _));
            Check(TerminalLimitText.TryReadProcesses("", out var noCount) && noCount is null);
            Check(TerminalLimitText.TryReadProcesses(" 32 ", out var count) && count == 32);
            foreach (var refused in new[] { "0", "-2", "1.5", "10001" })
                Check(!TerminalLimitText.TryReadProcesses(refused, out _));
            Check(TerminalLimitText.FormatCpu(null) == "" && TerminalLimitText.FormatMemory(null) == "" &&
                TerminalLimitText.FormatProcesses(null) == "" && TerminalLimitText.FormatProcesses(7) == "7");
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private static void CheckStoredDefaults()
    {
        var folder = Directory.CreateTempSubdirectory("al-terminal-limits-");
        var path = Path.Combine(folder.FullName, "preferences.json");
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon","DefaultTerminalCpuBasisPoints":500}""");
        var (old, notice) = new DesktopPreferencesStore(path).Read();
        Check(notice is null && old.DefaultLimits == TerminalJobLimits.None && old.LoadShellProfile);
        Check(DesktopPreferences.Default.DefaultLimits == TerminalJobLimits.None &&
            DesktopPreferences.Default.LoadShellProfile);
        var chosen = new TerminalJobLimits(null, 2UL << 30, 64);
        new DesktopPreferencesStore(path).Update(p => p with { DefaultLimits = chosen, LoadShellProfile = false });
        var (saved, _) = new DesktopPreferencesStore(path).Read();
        Check(saved.DefaultLimits == chosen && !saved.LoadShellProfile);
        Check(!(saved with { DefaultLimits = new(null, 1, null) }).IsValid() &&
            !(saved with { DefaultLimits = new(null, null, 0) }).IsValid());
        folder.Delete(recursive: true);
    }

    private static TerminalResourceSnapshot Reading(TerminalJobLimits limits) =>
        TerminalResourceSnapshot.Unsupported with
    {
        LocalCpuBasisPoints = limits.CpuBasisPoints is { } cpu ? ResourceReading<int>.Known(cpu) : NoCpu,
        LocalMemoryBytes = limits.MemoryBytes is { } memory ? ResourceReading<ulong>.Known(memory) : NoMemory,
        LocalProcesses = limits.Processes is { } count ? ResourceReading<int>.Known(count) : NoCpu
    };

    private static void CheckReadings()
    {
        var part = new TerminalJobLimits(null, 1UL << 30, null);
        Check(InForceLimits.Of(Reading(part)) == part);
        Check(InForceLimits.Of(Reading(TerminalJobLimits.None)) == TerminalJobLimits.None);
        Check(InForceLimits.Of(null) is null && InForceLimits.Of(TerminalResourceSnapshot.Unsupported) is null);
        Check(InForceLimits.Of(Reading(part) with
        {
            LocalProcesses = new(ResourceReadingState.Unknown, null)
        }) is null);
        Check(SessionCpuLimit.Confirmed(Reading(part)) is null);
        Check(SessionCpuLimit.Confirmed(Reading(TerminalJobLimits.Economical)) == 500);
        try
        {
            SessionCpuLimit.Confirmed(TerminalResourceSnapshot.Unsupported);
            throw new InvalidOperationException("An unreadable CPU limit was taken for none.");
        }
        catch (InvalidOperationException refused) when (refused.Message.StartsWith("Cannot verify",
            StringComparison.Ordinal)) { }
        Check(ResourceFormatting.Cpu(NoCpu) == "No limit" &&
            LimitSummary.Of(Reading(TerminalJobLimits.None)).Cpu == "No limit");
        var info = new SessionInfo(Guid.NewGuid(), "cmd", 1, 2, 3, true, false);
        var target = new ResourceTarget(Guid.NewGuid(), null, info.Id, 3, false, new SessionTarget(info.Id, 3, 1), 0);
        Check(new ResourceViewState(target, info, "cmd", Reading(TerminalJobLimits.None), null, null, false).CanApply);
    }

    private static async Task CheckWritesAsync()
    {
        var writes = new CpuLimitWrites();
        var id = Guid.NewGuid();
        await writes.ApplyAsync(id, null, () => Task.FromResult(Reading(TerminalJobLimits.None)));
        await RefusesAsync(() => writes.ApplyAsync(id, null,
            () => Task.FromResult(Reading(TerminalJobLimits.Economical))), "did not confirm");
        var before = writes.Revision(id);
        var wanted = new TerminalJobLimits(null, null, 8);
        await writes.ApplyLimitsAsync(id, wanted, () => Task.FromResult(Reading(wanted)));
        // A budget that read the earlier limit may no longer undo this change.
        Check(writes.Revision(id) > before);
        await RefusesAsync(() => writes.ApplyLimitsAsync(id, TerminalJobLimits.None,
            () => Task.FromResult(Reading(wanted))), "did not confirm");
    }

    private static async Task CheckRemovingBudgetsAsync()
    {
        var host = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var values = new Dictionary<Guid, int?> { [first] = 500, [second] = null };
        var writes = new CpuLimitWrites();
        var order = new List<Guid>();
        CpuBudgetChange[] changes =
        [
            new(new CpuAllocation(new(host, first), null), 1, 2, 4),
            new(new CpuAllocation(new(host, second), 200), 1, 3, 5)
        ];
        var result = await CpuBudgetApplication.ApplyChangesAsync(changes, () => true, Request);
        // Lowering "no limit" to a cap comes before removing the cap of another terminal.
        Check(result.Severity == NoticeSeverity.Success && order.SequenceEqual([second, first]));
        Check(values[first] is null && values[second] == 200);

        async Task<TerminalResourceSnapshot> Request(CpuBudgetChange change, CpuWrite? write, bool restoring)
        {
            var id = change.Allocation.Terminal.SessionId;
            var current = Reading(new(values[id], null, null));
            if (write is not { } wanted)
            {
                change.Capture(current, writes.Revision(id));
                return current;
            }
            change.Check(current, writes.Revision(id));
            return await writes.ApplyAsync(id, wanted.BasisPoints, () =>
            {
                order.Add(id);
                values[id] = wanted.BasisPoints;
                return Task.FromResult(Reading(new(wanted.BasisPoints, null, null)));
            }, change);
        }
    }

    // A budget that sets nothing removes the limit of the shell only. A value reaches all three terminals.
    private static async Task CheckOwnLimitsAsync()
    {
        CheckStarts();
        var host = Guid.NewGuid();
        var (shell, agent, extension) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        // The package of the extension declares 2 %, and its terminal runs with less now.
        var declared = new StartedLimits(LimitOrigin.Extension, 200);
        var values = new Dictionary<Guid, int?> { [shell] = 500, [agent] = 4000, [extension] = 100 };
        var writes = new CpuLimitWrites();
        var written = new List<Guid>();

        var result = await ApplyAsync(null);
        Check(written.SequenceEqual([shell]) && values[shell] is null);
        Check(values[agent] == 4000 && values[extension] == 100 && result.Message.StartsWith(
            "Verified 1 CPU limits on the host. 2 terminals keep their own limit.", StringComparison.Ordinal));
        written.Clear();
        result = await ApplyAsync(300);
        // The larger share raises the extension terminal up to its ceiling and not above it.
        Check(result.Severity == NoticeSeverity.Success && written.Count == 3);
        Check(values[shell] == 300 && values[agent] == 300 && values[extension] == 200);
        result = await ApplyAsync(100);
        Check(result.Severity == NoticeSeverity.Success && values.Values.All(value => value == 100));
        result = await ApplyAsync(150);
        Check(result.Severity == NoticeSeverity.Success && values.Values.All(value => value == 150));

        // The preview of the budget window names the same terminals and values. A terminal that nothing says
        // anything about counts as a shell.
        var started = new Dictionary<WorkspaceSessionLink, StartedLimits>
        {
            [new(host, agent)] = new(LimitOrigin.Agent),
            [new(host, extension)] = declared
        };
        var removal = OwnLimits.Written(Plan(null), started);
        Check(removal is [{ BasisPoints: null }] && removal[0].Terminal.SessionId == shell);
        var raise = OwnLimits.Written(Plan(300), started);
        Check(raise.Select(item => item.BasisPoints).SequenceEqual([300, 300, 200]));

        CpuAllocation[] Plan(int? share) =>
            [new(new(host, shell), share), new(new(host, agent), share), new(new(host, extension), share)];

        Task<CpuBudgetResult> ApplyAsync(int? share)
        {
            var plan = Plan(share);
            return CpuBudgetApplication.ApplyChangesAsync(
            [
                new(plan[0], 1, 2, 4), new(plan[1], 1, 3, 5, new(LimitOrigin.Agent)),
                new(plan[2], 1, 4, 6, declared)
            ], () => true, Request);
        }

        async Task<TerminalResourceSnapshot> Request(CpuBudgetChange change, CpuWrite? write, bool restoring)
        {
            var id = change.Allocation.Terminal.SessionId;
            var reading = Reading(new(values[id], null, null));
            if (write is not { } wanted)
            {
                change.Capture(reading, writes.Revision(id));
                return reading;
            }
            change.Check(reading, writes.Revision(id));
            return await writes.ApplyAsync(id, wanted.BasisPoints, () =>
            {
                // What the host does for a package that declares 2 % for its terminal.
                if (id == extension && wanted.BasisPoints is not <= 200)
                    throw new SessionProtocolException(SessionErrorCodes.LimitsUnavailable);
                written.Add(id);
                values[id] = wanted.BasisPoints;
                return Task.FromResult(Reading(new(wanted.BasisPoints, null, null)));
            }, change);
        }
    }

    // The host says who chose the limits of a terminal, so its name means nothing.
    private static void CheckStarts()
    {
        var reading = Reading(new(200, 1UL << 30, 4));
        Check(StartedLimits.Of(reading) == new StartedLimits(LimitOrigin.None));
        Check(StartedLimits.Of(reading with { Origin = LimitOrigin.Agent }) == new StartedLimits(LimitOrigin.Agent));
        Check(StartedLimits.Of(reading with { Origin = LimitOrigin.Extension, Ceiling = new(250, 1UL << 30, 4) }) ==
            new StartedLimits(LimitOrigin.Extension, 250));
        var capped = new StartedLimits(LimitOrigin.Extension, 200);
        Check(OwnLimits.Write(capped, 100) == 100 && OwnLimits.Write(capped, 200) == 200 &&
            OwnLimits.Write(capped, 300) == 200 && OwnLimits.Write(capped, null) is null);
        Check(OwnLimits.Write(new(LimitOrigin.Agent), 300) == 300 && OwnLimits.Write(default, 300) == 300);
    }

    // A terminal named like any shell keeps its limit, because the host says that an agent account started it.
    private static async Task CheckBudgetAsksHostAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "pwsh", 123, 456, 1, true, false);
        var host = Guid.NewGuid();
        using var peer = new SessionReconnectChecks.Peer(host);
        await using var controller = new SessionController(new SessionConnection(token => peer.OpenAsync(null, token)));
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var link = new WorkspaceSessionLink(host, session.Id);
        var target = new BudgetTarget(Guid.NewGuid(), "Budget", [], new()
        {
            [link] = new(controller, session.Epoch, session.ProcessId, true, session.Shell, session.StartedUtcTicks)
        }, true);
        var applying = new CpuBudgetApplication(controller, _ => target)
            .ApplyBudgetAsync(target, [new(link, null)], ct);
        await peer.ReplyAsync(await peer.ReceiveAsync("resources", ct), ct,
            resources: Reading(new(4000, null, null)) with { Origin = LimitOrigin.Agent });
        var result = await applying.WaitAsync(ct);
        Check(result.Message == "Nothing to change. 1 terminal keeps its own limit.");
    }

    private static async Task CheckLiveBudgetAsync()
    {
        var link = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var other = new WorkspaceSessionLink(link.OwnerGeneration, Guid.NewGuid());
        BudgetScreen[] screens =
        [
            new(Guid.NewGuid(), "Limited", [link], 0), new(Guid.NewGuid(), "Free", [other], 0)
        ];
        var policy = new WorkspaceBudget("", null, new Dictionary<Guid, int> { [screens[0].Id] = 1000 });
        Task Require(WorkspaceSessionLink terminal, int? points) => LiveCpuBudget.RequireAsync(terminal, points,
            () => true, () => Task.FromResult(policy), () => screens, null);

        await Require(link, 1000);
        await RefusesAsync(() => Require(link, null), "group budget");
        await RefusesAsync(() => Require(link, 1001), "group budget");
        await Require(other, null);
        await Require(other, 4000);
        var plan = CpuBudgetPlanner.Plan(screens, policy, null, WorkspaceBudgetAllocationSource.Settings);
        Check(plan.Single(a => a.Terminal == link).BasisPoints == 1000 &&
            plan.Single(a => a.Terminal == other).BasisPoints is null);
    }

    private sealed class Notices : INoticeWindow
    {
        internal List<(string Text, NoticeAction? Action)> Told { get; } = [];

        public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
            Told.Add((text, action));
    }

    private static void CheckReachedLimits()
    {
        var window = new Notices();
        var opened = new List<Guid>();
        var watch = new ReachedLimitNotices(window, id =>
        {
            opened.Add(id);
            return Task.CompletedTask;
        });
        var terminal = new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 1);
        var limited = Reading(new(null, null, 4)) with { ActiveProcesses = ResourceReading<int>.Known(3) };
        var full = limited with { ActiveProcesses = ResourceReading<int>.Known(4) };
        watch.Observe(terminal, "cmd · PID 7", limited);
        Check(window.Told.Count == 0);
        watch.Observe(terminal, "cmd · PID 7", full);
        watch.Observe(terminal, "cmd · PID 7", full);
        watch.Observe(terminal, "cmd · PID 7", limited);
        watch.Observe(terminal, "cmd · PID 7", full);
        Check(window.Told is [{ Action.Label: "Raise limit" }] &&
            window.Told[0].Text == "cmd · PID 7 reached its limit of 4 processes. New programs may not start.");
        window.Told[0].Action!.Run();
        Check(opened.SequenceEqual([terminal.Session]));
        // A failed reading does not forget what was said; another value of the limit does.
        watch.Observe(terminal, "cmd · PID 7", TerminalResourceSnapshot.Unsupported);
        watch.Observe(terminal, "cmd · PID 7", full);
        Check(window.Told.Count == 1);
        watch.Observe(terminal, "cmd · PID 7", full with { LocalProcesses = ResourceReading<int>.Known(8) });
        watch.Observe(terminal, "cmd · PID 7", full);
        Check(window.Told.Count == 2);

        var memory = Reading(new(null, 1UL << 30, null)) with
        {
            CurrentJobCommitBytes = ResourceReading<ulong>.Known(900UL << 20)
        };
        watch.Observe(terminal, "cmd · PID 7", memory);
        Check(window.Told.Count == 2);
        watch.Observe(terminal, "cmd · PID 7",
            memory with { CurrentJobCommitBytes = ResourceReading<ulong>.Known(1000UL << 20) });
        Check(window.Told.Count == 3 &&
            window.Told[2].Text == "cmd · PID 7 reached its limit of 1 GiB of memory. Programs may fail.");
        // Without limits there is nothing to reach.
        watch.Observe(terminal with { Session = Guid.NewGuid() }, "cmd", Reading(TerminalJobLimits.None) with
        {
            ActiveProcesses = ResourceReading<int>.Known(500),
            CurrentJobCommitBytes = ResourceReading<ulong>.Known(1UL << 40)
        });
        Check(window.Told.Count == 3);
    }

    private static void CheckUsageWithoutLimit()
    {
        var sampler = new TabCpuSampler();
        var tick = Stopwatch.Frequency;
        TabCpuTarget? first = new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 1);
        TabCpuTarget? second = new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 2);
        var free = Reading(TerminalJobLimits.None) with { TotalCpuTime100ns = ResourceReading<long>.Known(0) };
        foreach (var target in new[] { first, second })
        {
            sampler.Record(target!.Value, free, tick);
            sampler.Record(target!.Value, free with
            {
                TotalCpuTime100ns = ResourceReading<long>.Known(1_000_000L * Environment.ProcessorCount)
            }, 2 * tick);
        }
        Check(sampler.Aggregate([first], 2 * tick) is { Limit: 10_000 } one && Math.Abs(one.Fraction - .1) < .0001);
        // Two terminals without a limit share one processor.
        Check(sampler.Aggregate([first, second], 2 * tick) is { Limit: 10_000 } both &&
            Math.Abs(both.Fraction - .2) < .0001);
    }

    private static async Task CheckGroupSizesAsync()
    {
        var presenter = new AdmissionDomainPresenter(_ => Task.FromResult(new TerminalDomainsSnapshot(32, 0,
            [new("local", 32, 0, 32), new("background", 16, 0, 16)])));
        await presenter.LoadAsync(null, CancellationToken.None);
        // After "Automatic" come the groups; each takes as many terminals as the host allows it.
        Check(presenter.CanSetLimit(1, 32) && !presenter.CanSetLimit(1, 33));
        Check(presenter.CanSetLimit(2, 16) && !presenter.CanSetLimit(2, 17) && !presenter.CanSetLimit(2, 0));
    }

    private static async Task RefusesAsync(Func<Task> change, string reason)
    {
        try { await change(); }
        catch (InvalidOperationException refused)
            when (refused.Message.Contains(reason, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"A change was accepted that should be refused: {reason}.");
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"Terminal limit check failed at line {line}");
    }
}
