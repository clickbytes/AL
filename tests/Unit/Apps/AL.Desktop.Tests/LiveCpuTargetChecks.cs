using AL.Desktop;
using AL.Workspaces;

internal static class LiveCpuTargetChecks
{
    internal static async Task RunAsync()
    {
        // A stands for a pane that the inspector pins, B for the active one that a command changes.
        var a = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var b = new WorkspaceSessionLink(a.OwnerGeneration, Guid.NewGuid());
        var first = new BudgetScreen(Guid.NewGuid(), "First", [a], 0);
        var second = new BudgetScreen(Guid.NewGuid(), "Second", [b], 0);
        var policy = new WorkspaceBudget("", null,
            new Dictionary<Guid, int> { [first.Id] = 1000, [second.Id] = 200 });
        var read = false;
        Task Require(WorkspaceSessionLink terminal, int points, bool current = true) => LiveCpuBudget.RequireAsync(
            terminal, points, () => read && current, async () => { await Task.Yield(); read = true; return policy; },
            () => [first, second], 5000);

        await Require(b, 200);
        await Require(a, 1000);
        await RefusesAsync(() => Require(b, 300), "group budget");
        // The target is compared after the policy is read, not before.
        read = false;
        await RefusesAsync(() => Require(b, 100, current: false), "terminal changed");
        await RefusesAsync(() => Require(a with { SessionId = Guid.NewGuid() }, 100), "group budget");
        Console.WriteLine("PASS live CPU limit: checked against the budget of the terminal that changes");
    }

    private static async Task RefusesAsync(Func<Task> change, string reason)
    {
        try { await change(); }
        catch (InvalidOperationException refused) when (refused.Message.Contains(reason, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"A change was accepted that should be refused: {reason}.");
    }
}
