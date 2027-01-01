using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record BudgetScreen(Guid Id, string Title, WorkspaceSessionLink[] Terminals, int Missing);

/// <param name="BasisPoints">Null removes the limit of the terminal.</param>
internal sealed record CpuAllocation(WorkspaceSessionLink Terminal, int? BasisPoints)
{
    internal string Source { get; init; } = "";
}

internal static class CpuBudgetPlanner
{
    internal static CpuAllocation[] Plan(IReadOnlyList<BudgetScreen> screens, WorkspaceBudget policy,
        int? defaultTerminalCpuBasisPoints, WorkspaceBudgetAllocationSource defaultSource)
    {
        var domainScreens = screens
            .Select(screen => new WorkspaceBudgetScreen(screen.Id, screen.Terminals))
            .ToArray();
        var result = WorkspaceBudgetPlanner.Plan(domainScreens, policy, defaultTerminalCpuBasisPoints,
            TerminalResourceSnapshot.CpuPolicyMaxBasisPoints, defaultSource);
        if (result.Issue is { Kind: WorkspaceBudgetPlanIssueKind.InsufficientBudget } issue)
            throw new InvalidOperationException(
                $"Allow at least 0.01% for each of the {issue.MinimumBasisPoints} terminals.");

        return result.Allocations.Select(allocation => new CpuAllocation(allocation.Terminal, allocation.BasisPoints)
            { Source = ReasonLabel(allocation.Reason) }).ToArray();
    }

    internal static BudgetScreen[] Describe(IEnumerable<WorkspaceWindowSnapshot> windows)
    {
        return windows.SelectMany(window => window.Tabs).Select((tab, index) =>
        {
            var panes = tab.Root.EnumeratePanes().ToArray();
            return new BudgetScreen(tab.Id, tab.DisplayName ?? $"Screen {index + 1}",
                panes.Select(pane => pane.Session).OfType<WorkspaceSessionLink>().Distinct().ToArray(),
                panes.Count(pane => pane.Session is null));
        }).ToArray();
    }

    private static string ReasonLabel(WorkspaceBudgetAllocationReason reason)
    {
        var label = reason.Source switch
        {
            WorkspaceBudgetAllocationSource.Settings => "Settings",
            WorkspaceBudgetAllocationSource.Project => "Project",
            WorkspaceBudgetAllocationSource.Session => "Session",
            WorkspaceBudgetAllocationSource.Screen => "Screen",
            WorkspaceBudgetAllocationSource.Terminal => "Terminal",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
        if (reason.HostCapApplied) label += " · host cap";
        if (reason.CappedBy is not null) label += $" · capped by {ReasonLabel(reason.CappedBy)}";
        return label;
    }
}
