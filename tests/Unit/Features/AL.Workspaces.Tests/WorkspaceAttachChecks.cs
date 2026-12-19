using AL.Workspaces;

internal static class WorkspaceAttachChecks
{
    internal static void Run()
    {
        Guid generation = Guid.NewGuid(), replacement = Guid.NewGuid();
        WorkspacePaneSnapshot Pane(string profile, Guid session) =>
            new(Guid.NewGuid(), profile, Session: new(generation, session));

        var editor = Pane("editor", Guid.NewGuid());
        var build = Pane("build", Guid.NewGuid());
        var logs = Pane("logs", Guid.NewGuid());
        var runner = Pane("runner", Guid.NewGuid());
        var logsObserver = Pane("logs", logs.Session!.SessionId);
        var code = new WorkspaceTabSnapshot(Guid.NewGuid(), editor.Id,
            Split(editor, Split(build, logs)));
        var tests = new WorkspaceTabSnapshot(Guid.NewGuid(), runner.Id, Split(runner, logsObserver));
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tests.Id,
            [code, tests], new WorkspaceScreenSplit(WorkspaceSplitAxis.Horizontal, 60,
                new WorkspaceScreenLeaf(code.Id), new WorkspaceScreenLeaf(tests.Id)));
        var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "P3",
            WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [window]);
        var profiles = new HashSet<string> { "editor", "build", "logs", "runner" };
        var themes = new HashSet<string> { "Carbon" };
        var sessions = new[] { editor, build, logs, runner }.Select(pane => pane.Session!.SessionId).ToHashSet();
        var current = new WorkspaceOwnerInventory(generation, sessions, new HashSet<Guid>());
        WorkspaceAttachPlan Plan(WorkspaceOwnerInventory? owner, Guid? selected = null) =>
            WorkspaceRestorePlanner.PlanAttachments(snapshot, profiles, themes, owner, selected);

        var p3 = Plan(current);
        var expectedPanes = new[] { editor, build, logs, runner, logsObserver };
        Require(p3.Panes.SequenceEqual(WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, current)) &&
            p3.Panes.Select(pane => pane.PaneId).SequenceEqual(expectedPanes.Select(pane => pane.Id)) &&
            p3.Panes.All(pane => pane.Status == WorkspaceRestoreStatus.AttachAvailable) &&
            p3.Groups.Count == 4 && p3.Groups.Select(group => group.Link.SessionId).ToHashSet().SetEquals(sessions) &&
            p3.Groups.All(group => group.Link.OwnerGeneration == generation) &&
            p3.Groups.Single(group => group.Link == logs.Session).PaneIds.SequenceEqual([logs.Id, logsObserver.Id]),
            "P3 targets four terminals and preserves five pane observations across screens");

        var selected = Plan(current, logsObserver.Id);
        Require(selected.Panes.Single().PaneId == logsObserver.Id &&
            selected.Groups.Single().Link == logs.Session &&
            selected.Groups.Single().PaneIds.SequenceEqual([logsObserver.Id]),
            "selected pane leaves out its sibling observation");
        Reject(() => Plan(current, Guid.NewGuid()));
        Reject(() => WorkspaceRestorePlanner.PlanAttachments(snapshot, new HashSet<string> { "runner" }, themes, current));

        var p4 = Plan(current with { Generation = replacement });
        Require(p4.Groups.Count == 0 && p4.Panes.Zip(expectedPanes).All(pair =>
            pair.First is { Status: WorkspaceRestoreStatus.OwnerChanged, LiveAttachment: null } &&
            pair.First.PaneId == pair.Second.Id && pair.First.ProfileId == pair.Second.ProfileId),
            "P4 reuses no terminal ID across generations and preserves pane identities and profiles");
        Require(Plan(null).Panes.All(pane => pane.Status == WorkspaceRestoreStatus.Unknown) &&
            Plan(current with { Generation = Guid.Empty }).Groups.Count == 0,
            "unavailable inventory cannot authorize attachments");

        var closedLogs = Plan(current with { ClosedSessions = new HashSet<Guid> { logs.Session.SessionId } });
        Require(closedLogs.Groups.Count == 3 &&
            closedLogs.Panes.Where(pane => pane.ProfileId == "logs").All(pane =>
                pane is { Status: WorkspaceRestoreStatus.Closed, LiveAttachment: null }),
            "closed overrides stale live listing and removes both observers from the new plan");

        var otherGeneration = logsObserver with { Session = new(replacement, logs.Session.SessionId) };
        var unbound = runner with { Session = null };
        var updated = snapshot with { Windows = [window with { Tabs = [code, tests with { Root = Split(unbound, otherGeneration) }] }] };
        var mixed = WorkspaceRestorePlanner.PlanAttachments(updated, profiles, themes, current);
        Require(mixed.Groups.Single(group => group.Link == logs.Session).PaneIds.SequenceEqual([logs.Id]) &&
            mixed.Panes.Single(pane => pane.PaneId == logsObserver.Id).Status == WorkspaceRestoreStatus.OwnerChanged &&
            mixed.Panes.Single(pane => pane.PaneId == runner.Id).Status == WorkspaceRestoreStatus.Unbound,
            "same session ID in another generation is isolated and unbound pane stays unbound");
        Console.WriteLine("PASS P3/P4 grouped workspace attachment plan, selected scope and current owner status");
    }

    private static WorkspaceSplitSnapshot Split(WorkspaceNodeSnapshot first, WorkspaceNodeSnapshot second) =>
        new(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 50, first, second);

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected restore plan to reject invalid selection or profile.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
