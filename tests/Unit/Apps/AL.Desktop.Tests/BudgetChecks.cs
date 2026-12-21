using AL.Desktop;
using AL.Workspaces;

internal static class BudgetChecks
{
    internal static void Run()
    {
        var a = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var b = a with { OwnerGeneration = Guid.NewGuid() };
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var first = new BudgetScreen(firstId, "First", [a, a, b], 1);
        var second = new BudgetScreen(secondId, "Second", [a], 0);
        var screenPolicy = new WorkspaceBudget("", null, new Dictionary<Guid, int> { [firstId] = 100 })
        {
            Terminals = new Dictionary<WorkspaceSessionLink, int> { [a] = 200 }
        };
        var labeled = CpuBudgetPlanner.Plan([first], screenPolicy, 50, WorkspaceBudgetAllocationSource.Project);
        if (labeled.Single(item => item.Terminal == a).Source != "Terminal · capped by Screen" ||
            CpuBudgetPlanner.Plan([first], new("", 10000, new Dictionary<Guid, int>()), 500,
                WorkspaceBudgetAllocationSource.Settings).Any(item => item.Source != "Session · host cap") ||
            CpuBudgetPlanner.Plan([first], WorkspaceBudget.Empty, 700,
                WorkspaceBudgetAllocationSource.Project).Any(item => item.Source != "Project"))
            throw new InvalidOperationException("CPU budget adapter restores source labels");

        var insufficientReported = false;
        try
        {
            CpuBudgetPlanner.Plan([first, second], new("", 1, new Dictionary<Guid, int>()), 500,
                WorkspaceBudgetAllocationSource.Settings);
        }
        catch (InvalidOperationException failure) when
            (failure.Message == "Allow at least 0.01% for each of the 2 terminals.")
        {
            insufficientReported = true;
        }
        if (!insufficientReported || first.Terminals.Length != 3 || second.Terminals.Length != 1)
            throw new InvalidOperationException("Budget screens preserve duplicate pane links for the adapter.");

        var saved = new WorkspaceBudget("AL", 800, new Dictionary<Guid, int> { [firstId] = 120, [secondId] = 150 });
        var overrides = new Dictionary<WorkspaceSessionLink, int> { [a] = 400, [b] = 20 };
        var overridden = saved with { Terminals = overrides };
        var reset = BudgetDraft.From(overridden);
        reset.Terminals[a] = "";
        var cleared = reset.Parse(overridden, [first.Id, second.Id]);
        if (cleared.Terminals.ContainsKey(a) || cleared.Terminals[b] != 20)
            throw new InvalidOperationException("Reset clears only the selected terminal override");
        var drafts = new BudgetSelection();
        var left = Guid.NewGuid();
        var right = Guid.NewGuid();
        var draft = BudgetDraft.From(saved) with { Total = "6,75" };
        draft.Screens[first.Id] = "";
        drafts.Remember(left, saved, draft);
        var parsed = drafts.Get(left, saved).Parse(saved, [second.Id, first.Id]);
        if (parsed.SessionCpu != 675 || parsed.Screens.ContainsKey(first.Id) || parsed.Screens[second.Id] != 150 ||
            !drafts.Get(right, saved).Matches(saved) || drafts.Count != 1)
            throw new InvalidOperationException("Draft isolation, screen identity or decimal comma");
        drafts.Remember(left, saved, BudgetDraft.From(saved));
        if (drafts.Count != 0) throw new InvalidOperationException("Reverting clears dirty state");
        Console.WriteLine("PASS budget drafts, stable screen IDs, deduplication and CPU shares");
    }
}
