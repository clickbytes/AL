using AL.Desktop;
using AL.Workspaces;

internal static class ScreenMoveCoordinatorChecks
{
    private enum Scenario { Success, Stage, Release, Commit, Incomplete, ForeignPane, ForeignSession, OwnerChanged }

    internal static async Task RunAsync()
    {
        await CheckTransferAsync(Scenario.Success, "plan", "stage", "release", "commit");
        await CheckTransferAsync(Scenario.Stage, "plan", "stage", "rollback");
        await CheckTransferAsync(Scenario.Release, "plan", "stage", "release", "rollback");
        await CheckTransferAsync(Scenario.Commit, "plan", "stage", "release", "commit", "rollback");
        foreach (var scenario in new[] { Scenario.Incomplete, Scenario.ForeignPane, Scenario.ForeignSession, Scenario.OwnerChanged })
            await CheckTransferAsync(scenario, "plan", "rollback");
        Console.WriteLine("PASS single-use screen transfer, plan validation, commit order and rollback");
    }

    private static async Task CheckTransferAsync(Scenario scenario, params string[] expected)
    {
        var workspaceId = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var firstLink = new WorkspaceSessionLink(generation, Guid.NewGuid());
        var secondLink = new WorkspaceSessionLink(generation, Guid.NewGuid());
        var foreignLink = new WorkspaceSessionLink(generation, Guid.NewGuid());
        var first = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: firstLink);
        var second = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: secondLink);
        var split = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 50, first, second);
        var selected = new WorkspaceTabSnapshot(Guid.NewGuid(), first.Id, split);
        var unrelated = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: foreignLink);
        var other = new WorkspaceTabSnapshot(Guid.NewGuid(), unrelated.Id, unrelated);
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", other.Id,
            [other, selected], new WorkspaceScreenLeaf(other.Id));
        var move = new ScreenMoveCoordinator(workspaceId, window, selected.Id);
        var calls = new List<string>();
        var injected = new IOException($"Injected failure during {scenario}");
        var staging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<WorkspaceAttachPlan> Plan(WorkspaceSnapshot snapshot)
        {
            calls.Add("plan");
            var source = snapshot.Windows.Single();
            Require(snapshot.Info.WorkspaceId == workspaceId && source.Id == window.Id &&
                source.ActiveTabId == selected.Id && source.Tabs.Single() == selected && source.ScreenLayout is null,
                "plan contains only the requested screen");

            // Generate valid plans for different source data through the real planner.
            // A foreign terminal is live on the same host and still must be rejected.
            var candidate = scenario switch
            {
                Scenario.ForeignPane => second with { Id = unrelated.Id },
                Scenario.ForeignSession => second with { Session = foreignLink },
                _ => second
            };
            var tab = selected with { Root = split with { Second = candidate } };
            var input = snapshot with { Windows = [source with { Tabs = [tab] }] };
            var owner = new WorkspaceOwnerInventory(scenario == Scenario.OwnerChanged ? Guid.NewGuid() : generation,
                new HashSet<Guid> { firstLink.SessionId, secondLink.SessionId, foreignLink.SessionId }, new HashSet<Guid>());
            return Task.FromResult(WorkspaceRestorePlanner.PlanAttachments(input, new HashSet<string> { "cmd" },
                new HashSet<string> { "Carbon" }, owner, scenario == Scenario.Incomplete ? first.Id : null));
        }

        Task Stage(WorkspaceTabSnapshot tab, IReadOnlyList<WorkspacePaneRestore> attachments)
        {
            calls.Add("stage");
            Require(tab == selected && attachments.Count == 2 &&
                attachments.Any(p => p.PaneId == first.Id && p.LiveAttachment == firstLink) &&
                attachments.Any(p => p.PaneId == second.Id && p.LiveAttachment == secondLink),
                "stage receives both original terminals");
            if (scenario == Scenario.Stage) return Task.FromException(injected);
            return scenario == Scenario.Success ? staging.Task : Task.CompletedTask;
        }

        Task Release()
        {
            calls.Add("release");
            return scenario == Scenario.Release ? Task.FromException(injected) : Task.CompletedTask;
        }

        void Commit()
        {
            calls.Add("commit");
            Require(!move.Committed, "ownership changes only after commit returns");
            if (scenario == Scenario.Commit) throw injected;
        }

        Task Rollback()
        {
            calls.Add("rollback");
            Require(!move.Committed, "cannot roll back a committed screen");
            return Task.CompletedTask;
        }

        Task Transfer() => move.TransferAsync(Plan, Stage, Release, Commit, Rollback);
        async Task RejectReuseAsync()
        {
            try
            {
                await Transfer().WaitAsync(TimeSpan.FromSeconds(5));
                throw new Exception("A screen move was reused.");
            }
            catch (InvalidOperationException) { }
        }

        try
        {
            var pending = Transfer();
            if (scenario == Scenario.Success)
            {
                await RejectReuseAsync();
                Require(!pending.IsCompleted && !move.Committed && calls.SequenceEqual(["plan", "stage"]),
                    "the source remains attached during staging");
                staging.SetResult();
            }
            await pending;
            Require(scenario == Scenario.Success, $"expected {scenario} failure");
        }
        catch (IOException error) when (ReferenceEquals(error, injected)) { }
        catch (InvalidOperationException) when (scenario is Scenario.Incomplete or Scenario.ForeignPane or
            Scenario.ForeignSession or Scenario.OwnerChanged) { }
        Require(move.Committed == (scenario == Scenario.Success) && calls.SequenceEqual(expected),
            $"{scenario} order: {string.Join(", ", calls)}");

        await RejectReuseAsync();
        Require(calls.SequenceEqual(expected) && move.Committed == (scenario == Scenario.Success),
            $"reusing {scenario} cannot invoke callbacks or roll back twice");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
