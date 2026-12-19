using AL.Desktop;
using AL.Workspaces;

internal static class BudgetChecks
{
    internal static void Run()
    {
        var a = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var b = a with { OwnerGeneration = Guid.NewGuid() };
        var first = new BudgetScreen(Guid.NewGuid(), "First", [a, a, b], 1);
        var second = new BudgetScreen(Guid.NewGuid(), "Second", [a], 0);
        CpuAllocation[] Plan(int? total, int? screen = null) =>
            CpuBudgetPlanner.Plan([first, second], new("", total, screen.HasValue ?
                new Dictionary<Guid, int> { [second.Id] = screen.Value } : new Dictionary<Guid, int>()));
        var split = Plan(501);
        if (split.Length != 2 || split.Sum(x => x.BasisPoints) != 501 || split.Min(x => x.BasisPoints) != 250 ||
            Plan(10000).Any(x => x.BasisPoints != 500) || Plan(null).Length != 0 ||
            Plan(null, 122).Single() != new CpuAllocation(a, 122) ||
            Plan(600, 150).Single(x => x.Terminal == a).BasisPoints != 150)
            throw new InvalidOperationException("CPU budget scope, rounding or hard ceiling");
        try { Plan(1); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("CPU share rounded down to zero");
    }
}
