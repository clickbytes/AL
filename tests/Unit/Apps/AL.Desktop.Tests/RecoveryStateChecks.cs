using AL.Workspaces;

namespace AL.Desktop;

internal static class RecoveryStateChecks
{
    internal static void Run()
    {
        var one = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var two = one with { SessionId = Guid.NewGuid() };
        var three = one with { SessionId = Guid.NewGuid() };
        var mixed = RecoveryState.Of([Pane(one, SessionPaneState.Running), Pane(two, SessionPaneState.InBackground),
            Pane(three, SessionPaneState.Ended), Pane(three, SessionPaneState.Ended), Pane(null, SessionPaneState.Empty)]);
        Check(mixed is { Running: 2, Ended: 1, NeedsAttention: true }, "a shared terminal counts once");
        Sentence(mixed, "2 of 3 terminals are still running. 1 has ended.");
        Sentence(new(1, 2, false), "1 of 3 terminals is still running. 2 have ended.");
        Sentence(new(3, 0, false), "All 3 terminals are running.");
        Sentence(new(0, 3, false), "All 3 terminals have ended.");
        Sentence(new(1, 0, false), "The terminal is running.");
        Sentence(new(0, 1, false), "The terminal has ended.");
        Sentence(RecoveryState.Of([Pane(one, SessionPaneState.Unknown)]),
            "The session host is offline, so the state is unknown.");
        Check(!new RecoveryState(2, 0, false).NeedsAttention, "nothing to recover while all run");
        Console.WriteLine("PASS recovery state: counts and sentences");
    }

    private static SessionPane Pane(WorkspaceSessionLink? link, SessionPaneState state) =>
        new(new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: link), null, state);

    private static void Sentence(RecoveryState state, string expected) =>
        Check(state.Sentence == expected, $"expected “{expected}”, got “{state.Sentence}”");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
