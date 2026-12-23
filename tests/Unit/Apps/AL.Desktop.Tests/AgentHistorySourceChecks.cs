using AL.Agents;
using AL.Desktop;
using AL.Workspaces;

internal static class AgentHistorySourceChecks
{
    internal static void Run()
    {
        var recorded = Guid.NewGuid();
        var running = Guid.NewGuid();
        var gone = Guid.NewGuid();
        // Linked while the sessions are read: the host may neither list nor record it yet.
        var starting = Guid.NewGuid();
        var stored = new HashSet<Guid> { recorded, running, gone };
        var (linked, sessions) = AgentHistorySource.LinksThenSessionsAsync<string>(() => stored.ToHashSet(), () =>
        {
            stored.Add(starting);
            return Task.FromResult<string?>("sessions");
        }).GetAwaiter().GetResult();
        Check(sessions == "sessions" && linked.SetEquals([recorded, running, gone]),
            "a run that is linked while the sessions are read is not judged by them");
        var removed = AgentHistorySource.Unlinked(linked, [recorded], new HashSet<Guid> { running });
        Check(removed.SetEquals([gone]), "only a run that is neither recorded nor running loses its session");
        var (unknown, none) = AgentHistorySource.LinksThenSessionsAsync<string>(() => stored.ToHashSet(),
            () => Task.FromResult<string?>(null)).GetAwaiter().GetResult();
        Check(none is null && unknown.Count == 0, "no link is judged when the sessions of the host are not known");
        CheckUnconfirmed();
        Console.WriteLine("PASS agent history removes only the session links of runs that are gone and marks a guessed conversation");
    }

    // The host names the conversation of the start when the CLI never answered about the first message.
    private static void CheckUnconfirmed()
    {
        const string conversation = "11111111-aaaa-4aaa-8aaa-111111111111";
        var account = new AgentProfile(Guid.NewGuid(), "Work", "claude", new ConfigDirectoryAccount(@"C:\fixture\work"));
        var end = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var guessed = new AgentRun(Guid.NewGuid(), "claude", account.Id, @"C:\code\al", 1, 1, end.AddMinutes(-5),
            [new(conversation, end, end)], Ended: end, End: AgentRunEnd.Exited, StartedWith: conversation);
        const string other = "22222222-bbbb-4bbb-8bbb-222222222222";
        var confirmed = guessed with
        {
            Id = Guid.NewGuid(), StartedWith = other, Conversations = [new(other, end.AddMinutes(-4), end.AddMinutes(-1))]
        };
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = AgentHistory.Rows(new([guessed, confirmed], [account],
            new WorkspaceProjectCatalog([], new Dictionary<Guid, Guid>()), new Dictionary<Guid, Guid>(),
            new Dictionary<Guid, string>(), new HashSet<Guid>(), new HashSet<Guid>(), folders), null)
            .ToDictionary(row => row.Id);
        Check(rows[guessed.Id] is { CanResume: true, Note: AgentHistory.Unconfirmed }, "a guessed conversation is offered with a note");
        Check(rows[confirmed.Id] is { CanResume: true, Note: null }, "a confirmed conversation has no note");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException($"Agent history source: {message}");
    }
}
