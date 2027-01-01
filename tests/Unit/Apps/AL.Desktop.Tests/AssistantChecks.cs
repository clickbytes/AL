using System.Text.Json;
using AL.Desktop;
using AL.Memory;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class AssistantChecks
{
    internal static void Run()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var window = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var account = Guid.NewGuid();
        var session = new SessionInfo(Guid.NewGuid(), "pwsh", 10, DateTime.UtcNow.Ticks, 1, true, false);
        Check(AssistantPanes.Resolve(session.Id, null, [session]) == session, "unmounted live pane");
        Check(AssistantPanes.Resolve(session.Id, session, []) == session, "active controller");
        Check(AssistantPanes.Resolve(session.Id, session with { Id = Guid.NewGuid() }, [session]) is null,
            "a stale controller cannot stand in for the selected pane");
        Check(AssistantPanes.Resolve(session.Id, session with { Exited = true }, [session]) is null,
            "a closed pane cannot fall back to an old inventory");
        var pane = new PaneObservation(window, Guid.NewGuid(), Guid.NewGuid(), generation, session, account,
            new AgentStatus(AgentDisplayState.Waiting, null, null, DateTime.UtcNow.Ticks));
        var viewer = pane with { Pane = Guid.NewGuid(), Session = session with { CanWrite = false } };
        var membership = new Dictionary<Guid, Guid> { [window] = a };
        var catalog = new WorkspaceProjectCatalog([new(a, "Alpha", null), new(b, "Beta", null)], membership);
        var allowed = new HashSet<Guid> { a };
        var waiting = ActivityCollector.Live([viewer, pane], catalog, allowed).Single();
        Check(waiting.State == "waiting" && AssistantEvidence.Matches(waiting, pane, membership), "original writer");
        foreach (var other in new[] { viewer, pane with { Generation = Guid.NewGuid() }, pane with { Profile = Guid.NewGuid() },
                     pane with { Session = session with { Exited = true } } })
            Check(!AssistantEvidence.Matches(waiting, other, membership), "stale or different target");
        Check(!ActivityCollector.Live([pane], catalog, new HashSet<Guid> { b }).Any(), "unknown scope excluded");
        var hash = new string('a', 40);
        var log = $"{hash}\t2000000000\tChange with Polish text ąęł\n";
        var commit = ProjectEvidence.ParseLog(a, "root", log).Single();
        Check(commit.Target == hash && commit.Detail.EndsWith("ąęł", StringComparison.Ordinal), "read Git");
        var when = DateTimeOffset.UtcNow;
        using var report = JsonDocument.Parse($$"""
            {"mode":"full","commit":"{{hash}}","tree":"{{hash}}","finished":"2026-03-03T04:05:06Z",
             "passed":false,"log":"PRIVATE_SENTINEL"}
            """);
        var failure = ProjectEvidence.ParseReport(a, report.RootElement)!;
        Check(failure.State == "failed" && !failure.Detail.Contains("PRIVATE_SENTINEL"), "bounded report");
        var unrelated = failure with { ProjectId = b };
        var hints = new AssistantSuggestions();
        var midday = new DateTimeOffset(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);
        var live = waiting with { Occurred = midday.AddMinutes(-1) };
        Check(hints.Next([live, live], [a], midday) == live && hints.Next([live], [b], midday) is null,
            "one waiting suggestion within scope");
        hints.Silence(a, midday.AddMinutes(30));
        Check(hints.Next([live], [a], midday) is null && hints.Next([live], [a], midday.AddHours(1)) == live &&
            hints.Next([live], [a], midday.AddHours(11)) is null, "snooze and quiet hours");
        hints.Silence(a, DateTimeOffset.MaxValue);
        Check(hints.Next([live], [a], midday.AddDays(1)) is null, "mute");
        hints.Clear();
        Check(hints.Next([live with { State = "done" }], [a], midday) is null &&
            hints.Next([live with { Occurred = midday }], [a], midday) is null, "resolved and transient waits");
        var options = new AssistantOptions([new(a, "Alpha", null, null)], null, 90, false);
        var packet = AssistantEvidence.Build(options, [commit, waiting, unrelated], [waiting]);
        Check(packet.Sources.Length == 2 && packet.References.Values.All(x => x.ProjectId == a) &&
            packet.Sources.Count(x => x.Waiting) == 1, "permission and deduplication");
        Check(AssistantEvidence.Since(0, when) == when.AddHours(-12), "default 12 hours");
        Console.WriteLine("PASS Assistant sources, scope, suggestions, identity and evidence selection");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("AL Assistant: " + stage);
    }
}
