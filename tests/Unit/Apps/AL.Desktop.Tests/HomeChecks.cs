using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class HomeChecks
{
    internal static void Run()
    {
        CheckRunningTerminals();
        CheckGroups();
        Console.WriteLine("PASS Home: running terminals by host generation, both groups, five recent rows and plurals");
    }

    private static void CheckRunningTerminals()
    {
        var generation = Guid.NewGuid();
        var running = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, false, false);
        var exited = running with { Id = Guid.NewGuid(), Exited = true };
        var older = Saved("Older", DateTimeOffset.UtcNow.AddDays(-1), generation, running.Id, exited.Id);
        var newer = Saved("Newer", DateTimeOffset.UtcNow, Guid.NewGuid(), running.Id);
        var never = new WorkspaceCatalogEntry(Guid.NewGuid(), "Never saved");
        var saved = new Dictionary<Guid, WorkspaceSnapshot>
        {
            [older.Entry.WorkspaceId] = older.Snapshot,
            [newer.Entry.WorkspaceId] = newer.Snapshot
        };
        var reader = new SessionSummaryReader(() => [never, older.Entry, newer.Entry],
            id => saved.GetValueOrDefault(id));
        var read = reader.Read(new SessionHostInventory(generation, 1, [running, exited]));
        Check(read.Select(session => session.Name).SequenceEqual(["Newer", "Older", "Never saved"]), "last used comes first");
        Check(read.Select(session => session.Running).SequenceEqual([0, 1, 0]),
            "only a listed terminal of this host that has not exited runs");
        Check(read[1].Screens == 1 && read[2] is { Screens: 0, LastUsed: null }, "screens of the newest layout");
        Check(reader.Read(null).All(session => session.Running is null), "without a host the state is unknown");
        Check(read[1].State == "1 screen · 1 running" && read[0].State == "1 screen · not running" &&
            reader.Read(null)[1].State == "1 screen · state unknown", "row text");
        var id = older.Entry.WorkspaceId;
        var closed = reader.ReadDetail(id, "Older", new SessionHostInventory(generation, 1, [running, exited]));
        Check(closed is { HasWindow: false, HasScreens: false } && closed.Screens.Single().Panes.Select(pane => pane.State)
            .SequenceEqual([SessionPaneState.InBackground, SessionPaneState.Ended]), "a closed session");
        var open = new Dictionary<Guid, OpenSession>
        {
            [id] = new("Older", older.Snapshot.Windows[0].Tabs, new HashSet<Guid>())
        };
        var shown = reader.ReadDetail(id, "Older", new SessionHostInventory(generation, 1, [running, exited]), open);
        Check(shown is { HasWindow: true, HasScreens: true } && shown.Screens.Single().Panes.Select(pane => pane.State)
            .SequenceEqual([SessionPaneState.Running, SessionPaneState.Ended]), "an open session");
    }

    private static void CheckGroups()
    {
        var sessions = Enumerable.Range(1, 7)
            .Select(number => new SessionSummary(Guid.NewGuid(), $"S{number}", number, number <= 2 ? number : 0,
                DateTimeOffset.UtcNow.AddHours(-number)))
            .ToArray();
        var model = HomePresenter.Build(sessions, new HashSet<Guid> { sessions[0].Id }, connected: true, running: 1);
        Check(model.Continue is [{ Name: "S2", Detail: "2 running" }], "Continue has no session that a window shows");
        Check(model.Recent.Select(row => row.Name).SequenceEqual(["S1", "S2", "S3", "S4", "S5"]), "five recent rows");
        Check(model.Recent[0].Detail == "1 screen · 1 running" && model.Recent[2].Detail == "not running", "row details");
        Check(model.HostLine == "Session host connected · 1 terminal running" && !model.NoSessions, "one terminal");
        Check(HomePresenter.Build(sessions, new HashSet<Guid>(), true, 2).HostLine ==
            "Session host connected · 2 terminals running", "two terminals");
        Check(HomePresenter.Build(sessions, new HashSet<Guid>(), false, 0).HostLine == "Session host offline", "offline");
        var empty = HomePresenter.Build([], new HashSet<Guid>(), true, 0);
        Check(empty is { NoSessions: true, HostLine: null, Recent.Count: 0, Continue.Count: 0 }, "empty state");
        Check(!HomePresenter.Build(null, new HashSet<Guid>(), true, 0).NoSessions, "unread is not empty");
    }

    private static (WorkspaceCatalogEntry Entry, WorkspaceSnapshot Snapshot) Saved(string name, DateTimeOffset at,
        Guid generation, params Guid[] terminals)
    {
        WorkspaceNodeSnapshot root = Pane(generation, terminals[0]);
        foreach (var terminal in terminals.Skip(1))
            root = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, root,
                Pane(generation, terminal));
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), root.Id, root);
        var id = Guid.NewGuid();
        return (new(id, name), new(
            new(Guid.NewGuid(), id, at, null, WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion),
            [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, tab.Id, [tab])]));
    }

    private static WorkspacePaneSnapshot Pane(Guid generation, Guid terminal) =>
        new(Guid.NewGuid(), "cmd", Session: new(generation, terminal));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
