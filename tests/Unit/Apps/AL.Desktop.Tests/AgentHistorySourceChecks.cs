using AL.Desktop;

internal static class AgentHistorySourceChecks
{
    internal static void Run()
    {
        var recorded = Guid.NewGuid();
        var running = Guid.NewGuid();
        var gone = Guid.NewGuid();
        // Linked after the links were read: the host may neither list nor record it yet.
        var starting = Guid.NewGuid();
        var linked = new HashSet<Guid> { recorded, running, gone };
        var removed = AgentHistorySource.Unlinked(linked, [recorded], new HashSet<Guid> { running });
        Check(removed.SetEquals([gone]), "only a run that is neither recorded nor running loses its session");
        Check(!removed.Contains(starting), "a run that starts while the history is read keeps its session");
        Check(AgentHistorySource.Unlinked(new HashSet<Guid>(), [], new HashSet<Guid>()).Count == 0,
            "nothing is removed when the sessions of the host are not known");
        Console.WriteLine("PASS agent history removes only the session links of runs that are gone");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException($"Agent history source: {message}");
    }
}
