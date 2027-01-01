using System.Diagnostics;
using System.Text.Json;
using AL.Desktop;
using AL.Session.Contracts;

internal static class DevToolsChecks
{
    internal static void Run()
    {
        CheckSnapshotJson();
        CheckDiagnostics();
        CheckSelfUsage();
        CheckThemeTour();
        CheckThemeTourRunner();
        CheckEffectsOverride();
        CheckTitleAndFakes();
        Console.WriteLine("PASS dev tools: snapshot JSON, diagnostics, self-usage, theme tour, effects override, title and fake commands");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static ResourceReading<T> Known<T>(T value) where T : struct => ResourceReading<T>.Known(value);

    private static void CheckSnapshotJson()
    {
        var now = Stopwatch.GetTimestamp();
        var snapshot = TerminalResourceSnapshot.Unsupported with
        {
            LocalCpuBasisPoints = Known(250),
            LocalMemoryBytes = Known(123456789UL),
            TotalCpuTime100ns = Known(42L)
        };
        History([], snapshot, now);
        var samples = new[]
        {
            new TerminalResourceSample(now - Stopwatch.Frequency, 100, 2048UL, 500, 4096UL),
            new TerminalResourceSample(now, null, null, null)
        };
        using var document = JsonDocument.Parse(ResourceSnapshotJson.Write(snapshot, samples, now));
        var root = document.RootElement;
        var local = root.GetProperty("snapshot").GetProperty("localCpuBasisPoints");
        Check(local.GetProperty("state").GetString() == "Known" && local.GetProperty("value").GetInt32() == 250, "known reading");
        Check(root.GetProperty("snapshot").GetProperty("localMemoryBytes").GetProperty("value").GetUInt64() == 123456789UL, "ulong reading");
        var unsupported = root.GetProperty("snapshot").GetProperty("requestedCpuBasisPoints");
        Check(unsupported.GetProperty("state").GetString() == "Unsupported" &&
            unsupported.GetProperty("value").ValueKind == JsonValueKind.Null, "unsupported reading must keep a null value");
        var history = root.GetProperty("history");
        Check(history.GetArrayLength() == 2, "history length");
        var first = history[0];
        Check(first.GetProperty("cpuBasisPoints").GetInt32() == 100 && first.GetProperty("commitBytes").GetUInt64() == 2048UL &&
            first.GetProperty("appliedLimitBasisPoints").GetInt32() == 500 && first.GetProperty("peakBytes").GetUInt64() == 4096UL,
            "sample values");
        Check(Math.Abs(first.GetProperty("ageMs").GetInt64() - 1000) <= 1, "sample age is relative to the snapshot time");
        foreach (var name in new[] { "cpuBasisPoints", "commitBytes", "appliedLimitBasisPoints", "peakBytes" })
            Check(history[1].GetProperty(name).ValueKind == JsonValueKind.Null, $"{name} of an empty sample must be null");
        Check(root.TryGetProperty("capturedUtc", out _), "capture time");
    }

    // Empty history and a missing snapshot must still be valid JSON.
    private static void History(IReadOnlyList<TerminalResourceSample> history, TerminalResourceSnapshot? snapshot, long now)
    {
        using var document = JsonDocument.Parse(ResourceSnapshotJson.Write(snapshot, history, now));
        Check(document.RootElement.GetProperty("history").GetArrayLength() == 0, "empty history");
        using var missing = JsonDocument.Parse(ResourceSnapshotJson.Write(null, history, now));
        Check(missing.RootElement.GetProperty("snapshot").ValueKind == JsonValueKind.Null, "null snapshot");
    }

    private static void CheckDiagnostics()
    {
        var text = DiagnosticsReport.Format(new("1.2.3", ".NET 10", "Windows 10", "X64", 8, 1.25, 1040, 680,
            "Carbon", "Segoe UI", "Consolas", false, true, true, 3, 2, @"C:\dev", "PowerShell 7 · PID 1"));
        foreach (var line in new[]
        {
            "App: 1.2.3", "OS: Windows 10 (X64)", "Processors: 8", "Scale: 1.25x", "Window: 1040x680 DIP", "Theme: Carbon",
            "Reduced effects: off (dev override)", "Dev mode: on", "Screens: 3", "Panes on screen: 2", @"Dev folder: C:\dev"
        })
            Check(text.Split('\n').Contains(line), $"diagnostics line '{line}' missing:\n{text}");
        Check(text.EndsWith('\n') && !text.Contains('\r'), "diagnostics uses LF line ends");
    }

    private static void CheckSelfUsage()
    {
        var tracker = new SelfUsageTracker();
        const long mb = 1048576;
        var first = tracker.Describe(new(10 * mb, 100 * mb, 500, 40));
        Check(first.Contains("managed 10.0 MB (±0)") && first.Contains("handles 500 (±0)"), "first measurement is the baseline: " + first);
        var second = tracker.Describe(new(12 * mb, 99 * mb, 503, 38));
        Check(second.Contains("managed 12.0 MB (+2.0 MB)") && second.Contains("working set 99.0 MB (-1.0 MB)") &&
            second.Contains("handles 503 (+3)") && second.Contains("threads 38 (-2)"), "delta against the baseline: " + second);
        tracker.Reset();
        Check(!tracker.HasBaseline, "reset clears the baseline");
        Check(tracker.Describe(new(20 * mb, 100 * mb, 510, 40)).Contains("managed 20.0 MB (±0)"), "reset starts a new baseline");
        var live = SelfUsageProbe.Read();
        Check(live.ManagedBytes > 0 && live.WorkingSetBytes > 0 && live.Handles > 0 && live.Threads > 0, "the probe reads the live process");
    }

    private static void CheckThemeTour()
    {
        var applied = new List<string>();
        var themes = TerminalTheme.All;
        var tour = new ThemeTour(themes, themes[2], theme => applied.Add(theme.Name));
        var seen = new List<string>();
        while (tour.MoveNext()) seen.Add(tour.Current!.Name);
        Check(seen.SequenceEqual(themes.Select(theme => theme.Name)), "the tour shows every theme in order");
        Check(applied.Count == themes.Count + 1 && applied[^1] == themes[2].Name, "the original theme is restored at the end");
        Check(!tour.Active && !tour.MoveNext(), "a finished tour stays finished");

        applied.Clear();
        var cut = new ThemeTour(themes, themes[1], theme => applied.Add(theme.Name));
        cut.MoveNext();
        cut.MoveNext();
        cut.Cancel();
        cut.Cancel();
        Check(applied.SequenceEqual([themes[0].Name, themes[1].Name, themes[1].Name]), "cancelling restores once: " + string.Join(",", applied));
        Check(!cut.MoveNext(), "a cancelled tour does not continue");
    }

    private static void CheckThemeTourRunner()
    {
        var themes = TerminalTheme.All;
        var applied = new List<string>();
        var visited = ThemeTourRunner.RunAsync(new(themes, themes[3], theme => applied.Add(theme.Name)),
            _ => Task.CompletedTask, CancellationToken.None).GetAwaiter().GetResult();
        Check(visited == themes.Count && applied[^1] == themes[3].Name, "the runner visits every theme and restores");

        applied.Clear();
        using var cancel = new CancellationTokenSource();
        visited = ThemeTourRunner.RunAsync(new(themes, themes[0], theme => applied.Add(theme.Name)), theme =>
        {
            if (theme != themes[2]) return Task.CompletedTask;
            cancel.Cancel();
            return Task.Delay(Timeout.Infinite, cancel.Token);
        }, cancel.Token).GetAwaiter().GetResult();
        Check(visited == 2 && applied.Count == 4 && applied[^1] == themes[0].Name,
            $"cancelling mid-tour stops and restores (visited {visited}): {string.Join(",", applied)}");

        applied.Clear();
        try
        {
            ThemeTourRunner.RunAsync(new(themes, themes[0], theme => applied.Add(theme.Name)),
                _ => throw new IOException("disk full"), CancellationToken.None).GetAwaiter().GetResult();
            throw new InvalidOperationException("A failing visit must surface.");
        }
        catch (IOException) { }
        Check(applied.Count == 2 && applied[^1] == themes[0].Name, "a failing visit still restores the original theme");
    }

    private static void CheckEffectsOverride()
    {
        var saved = DesktopPreferences.Default with { ReducedEffects = null };
        var effects = new EffectsOverride();
        var forced = effects.Toggle(saved, effectiveReduced: false);
        Check(forced.ReducedEffects == true && effects.Active, "the first toggle forces the opposite of the effective value");
        var back = effects.Toggle(forced, effectiveReduced: true);
        Check(back.ReducedEffects is null && !effects.Active, "the second toggle restores the saved value");

        forced = effects.Toggle(saved, effectiveReduced: false);
        Check(effects.Restore(forced)!.ReducedEffects is null && !effects.Active, "restore on dev off");
        Check(effects.Restore(saved) is null, "nothing to restore afterwards");

        forced = effects.Toggle(saved, effectiveReduced: false);
        var replacedBySettings = saved with { ReducedEffects = false };
        Check(effects.Restore(replacedBySettings) is null, "preferences replaced by settings must not be overwritten");
    }

    private static void CheckTitleAndFakes()
    {
        Check(DevTitle.Compose("AL’s Terminal", true) == "AL’s Terminal · DEV", "marker added");
        Check(DevTitle.Compose("AL’s Terminal · DEV", true) == "AL’s Terminal · DEV", "marker added once");
        Check(DevTitle.Compose("AL’s Terminal · DEV", false) == "AL’s Terminal", "marker removed");
        Check(DevTitle.Compose("AL’s Terminal", false) == "AL’s Terminal" && DevTitle.Compose(null, false) == "", "plain title unchanged");

        var fakes = FakePaletteCommands.Create(500).ToArray();
        Check(fakes.Length == 500 && fakes.Select(command => command.Identity).Distinct().Count() == 500, "500 distinct fake commands");
        Check(fakes[0].Id == "dev.tools.fake.1" && fakes[^1].Id == "dev.tools.fake.500", "fake command ids");
        Check(fakes.All(command => command.Execute().IsCompletedSuccessfully), "fake commands do nothing");
        var state = new PaletteState();
        state.Open(fakes);
        state.Filter("fake command 07");
        Check(state.Results.Length > 0 && state.Results.All(command => command.Title.Contains("07")), "fake commands filter by title");
        state.Filter("fake command");
        Check(state.Results.Length == 500, "the developer search lists all fake commands");
        state.Filter("");
        Check(state.Results.Length == 12, "clearing the developer search restores the short palette");
    }
}
