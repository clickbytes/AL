using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Refuses a live CPU limit above what the saved group budget leaves for that terminal.</summary>
internal static class LiveCpuBudget
{
    /// <param name="terminal">
    /// The one that the write changes. A command can change another terminal than the inspector shows.
    /// </param>
    /// <param name="stillTarget">Asked after the policy is read, because that takes a while.</param>
    internal static async Task RequireAsync(WorkspaceSessionLink terminal, int basisPoints, Func<bool> stillTarget,
        Func<Task<WorkspaceBudget>> readPolicy, Func<BudgetScreen[]?> liveScreens, int defaultCpu)
    {
        var policy = await readPolicy();
        if (!stillTarget()) throw new InvalidOperationException("The selected terminal changed.");
        if (policy.SessionCpu is null && policy.Screens.Count == 0) return;
        var ceilings = policy with { Terminals = new Dictionary<WorkspaceSessionLink, int>() };
        var cap = liveScreens() is not { } screens ? null : CpuBudgetPlanner.Plan(screens, ceilings, defaultCpu,
                WorkspaceBudgetAllocationSource.Settings)
            .SingleOrDefault(a => a.Terminal == terminal);
        if (cap is null || basisPoints > cap.BasisPoints)
            throw new InvalidOperationException("The saved group budget limits this change. Review the session in Resources.");
    }
}
