using AL.Desktop;
using Avalonia.Input;

/// <summary>When the user is called back, where the command goes next, and the settings of both.</summary>
internal static class AgentAttentionChecks
{
    internal static void Run()
    {
        CheckDelays();
        CheckRunsAndSpacing();
        CheckMonitor();
        CheckCycle();
        CheckPreferences();
        Console.WriteLine("PASS agent attention delays, spacing, first list, viewed pane, flashed window, cycling and settings");
    }

    private static void CheckDelays()
    {
        var (clock, rules, one) = (new Clock(), (AgentAttention?)null, Guid.NewGuid());
        rules = new(clock);
        var already = Guid.NewGuid();
        Check(rules.Next(States((already, AgentDisplayState.Waiting, 1)), null, true) is null, "The first list is quiet.");
        clock.Advance(60);
        Check(rules.Next(States((already, AgentDisplayState.Waiting, 1)), null, true) is null, "It stays quiet.");

        var states = States((already, AgentDisplayState.Waiting, 1), (one, AgentDisplayState.Waiting, 2));
        Check(rules.Next(states, null, true) is null, "A new wait is not signalled at once.");
        clock.Advance(2);
        Check(rules.Next(states, null, true) is null, "Nor before three seconds.");
        clock.Advance(1);
        Check(rules.Next(states, null, true) == one, "A lasting wait is signalled.");
        clock.Advance(60);
        Check(rules.Next(states, null, true) is null, "One signal for one change.");

        states = States((one, AgentDisplayState.Failed, 3));
        rules.Next(states, null, true);
        clock.Advance(3);
        Check(rules.Next(states, null, true) == one, "A lasting failure is signalled.");

        clock.Advance(60);
        states = States((one, AgentDisplayState.Waiting, 4));
        Check(rules.Next(states, one, true) is null, "The viewed pane is not signalled.");
        clock.Advance(3);
        Check(rules.Next(states, null, true) is null, "What the user has looked at is not signalled later.");

        states = States((one, AgentDisplayState.Waiting, 5));
        rules.Next(states, null, false);
        clock.Advance(3);
        Check(rules.Next(states, null, false) is null && rules.Next(states, null, true) is null,
            "Nothing is signalled while the setting is off, or for it afterwards.");

        states = States((one, AgentDisplayState.Waiting, 6));
        rules.Next(states, null, true);
        clock.Advance(1);
        rules.Next(States((one, AgentDisplayState.Working, 7)), null, true);
        clock.Advance(5);
        Check(rules.Next(States((one, AgentDisplayState.Working, 7)), null, true) is null,
            "A wait that ended is not signalled.");

        Check(rules.Next(null, null, true) is null, "Unknown states are quiet.");
        states = States((one, AgentDisplayState.Waiting, 8));
        rules.Next(states, null, true);
        clock.Advance(30);
        Check(rules.Next(states, null, true) is null, "The first list after a lost connection is quiet.");
    }

    private static void CheckRunsAndSpacing()
    {
        var clock = new Clock();
        var rules = new AgentAttention(clock);
        Guid one = Guid.NewGuid(), two = Guid.NewGuid();
        rules.Next(States(), null, true);

        rules.Next(States((one, AgentDisplayState.Working, 1)), null, true);
        clock.Advance(29);
        Check(rules.Next(States((one, AgentDisplayState.Done, 2)), null, true) is null, "A short run ends quietly.");
        clock.Advance(20);
        Check(rules.Next(States((one, AgentDisplayState.Done, 2)), null, true) is null, "Time after it does not count.");

        rules.Next(States((one, AgentDisplayState.Working, 3)), null, true);
        clock.Advance(20);
        rules.Next(States((one, AgentDisplayState.Waiting, 4)), null, true);
        clock.Advance(2);
        rules.Next(States((one, AgentDisplayState.Working, 5)), null, true);
        clock.Advance(10);
        Check(rules.Next(States((one, AgentDisplayState.Done, 6)), null, true) == one,
            "A run of thirty working seconds is signalled when done, also with a question in it.");

        clock.Advance(60);
        var both = States((one, AgentDisplayState.Waiting, 7), (two, AgentDisplayState.Waiting, 8));
        rules.Next(both, null, true);
        clock.Advance(3);
        Check(rules.Next(both, null, true) == one, "The longest waiting terminal is signalled first.");
        clock.Advance(9);
        Check(rules.Next(both, null, true) is null, "At most one signal in ten seconds.");
        clock.Advance(1);
        Check(rules.Next(both, null, true) == two, "The next one follows after the spacing.");
    }

    private static void CheckMonitor()
    {
        var clock = new Clock();
        var states = new AgentStates();
        var main = new Window();
        var other = new Window();
        var flashed = new List<IAgentWindow>();
        var monitor = new AgentAttentionMonitor(states, new AgentAttention(clock), () => [main, other], flashed.Add);
        var source = new object();
        Guid held = Guid.NewGuid(), loose = Guid.NewGuid(), finished = Guid.NewGuid();
        other.Held = held;
        states.Report(source, []);
        monitor.Evaluate();

        main.Viewed = finished;
        states.Report(source, [new(finished, new(AL.Session.Contracts.ProgramState.Done, null, null, null, 1))]);
        monitor.Evaluate();
        Check(states.Find(finished) is null, "A finished run in the active pane counts as seen.");

        foreach (var session in new[] { held, loose })
        {
            states.Report(source, [new(session, new(AL.Session.Contracts.ProgramState.Blocked, null, null, null, 2))]);
            monitor.Evaluate();
            clock.Advance(20);
            monitor.Evaluate();
        }
        Check(flashed.SequenceEqual(new IAgentWindow[] { other, main }),
            "The window of the pane flashes, or the main window when no window has one.");
    }

    private static void CheckCycle()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        Check(WaitingAgentCycle.Next([], a) is null, "Nothing to go to.");
        Check(WaitingAgentCycle.Next([a, b, c], null) == a && WaitingAgentCycle.Next([a, b, c], Guid.NewGuid()) == a,
            "From another terminal it goes to the longest waiting one.");
        Check(WaitingAgentCycle.Next([a, b, c], a) == b && WaitingAgentCycle.Next([a, b, c], c) == a &&
            WaitingAgentCycle.Next([a], a) == a, "It moves on and starts over.");
    }

    private static void CheckPreferences()
    {
        var plain = ShortcutSelection.From(DesktopPreferences.Default);
        Check(plain.NextWaiting == Key.A && plain.IsValid && ShellBinding.Resolve(Key.A,
            KeyModifiers.Control | KeyModifiers.Shift) is null, "Ctrl+Shift+A is the free default.");
        var used = DesktopPreferences.Default with { SplitRightShortcut = Key.A };
        Check(ShortcutSelection.From(used) is { NextWaiting: null, SplitRight: Key.A, IsValid: true } && used.IsValid(),
            "A file that already uses the key stays valid and keeps it.");
        Check(ShortcutSelection.From(used with { NextWaitingShortcut = Key.B }).NextWaiting == Key.B,
            "A chosen key is kept.");

        var folder = Directory.CreateTempSubdirectory("al-attention-");
        var path = Path.Combine(folder.FullName, "preferences.json");
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon","CommandsShortcut":18,"PaletteShortcut":59,"SplitRightShortcut":44}""");
        var (old, message) = new DesktopPreferencesStore(path).Read();
        Check(message is null && old.FlashOnAgentAttention is null, "A file without the setting keeps flashing on.");

        var presenter = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        presenter.Load();
        presenter.StageField(new("terminal", "terminal.agentAttention"), false);
        Check(presenter.ApplyDraft() && new DesktopPreferencesStore(path).Read().Preferences.FlashOnAgentAttention == false,
            "The setting is saved.");
        Check(SettingsFieldCatalog.Find("flash agent").Any(entry => entry.Target.FieldId == "terminal.agentAttention"),
            "Settings search finds it.");
        folder.Delete(recursive: true);
    }

    private static Dictionary<Guid, AgentStatus> States(params (Guid Id, AgentDisplayState State, long Ticks)[] items) =>
        items.ToDictionary(item => item.Id, item => new AgentStatus(item.State, null, null, item.Ticks));

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class Window : IAgentWindow
    {
        internal Guid? Viewed { get; set; }
        internal Guid? Held { get; set; }
        public Guid? ViewedSession => Viewed;
        public bool FlashesForAgents => true;
        public bool Shows(Guid session) => Held == session;
    }

    private sealed class Clock : TimeProvider
    {
        private long seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => seconds;
        internal void Advance(long by) => seconds += by;
    }
}
