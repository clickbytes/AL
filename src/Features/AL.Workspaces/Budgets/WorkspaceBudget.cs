namespace AL.Workspaces;

public sealed record WorkspaceBudget(string Project, int? SessionCpu, IReadOnlyDictionary<Guid, int> Screens)
{
    public IReadOnlyDictionary<WorkspaceSessionLink, int> Terminals { get; init; } =
        new Dictionary<WorkspaceSessionLink, int>();

    public static WorkspaceBudget Empty => new("", null, new Dictionary<Guid, int>());
}

public sealed record WorkspaceBudgetScreen(Guid Id, IReadOnlyList<WorkspaceSessionLink> Terminals);

public enum WorkspaceBudgetAllocationSource { Settings, Project, Session, Screen, Terminal }

public sealed record WorkspaceBudgetAllocationReason(
    WorkspaceBudgetAllocationSource Source,
    WorkspaceBudgetAllocationReason? CappedBy = null,
    bool HostCapApplied = false);

/// <param name="BasisPoints">Null when nothing limits the terminal.</param>
public sealed record WorkspaceBudgetAllocation(
    WorkspaceSessionLink Terminal,
    int? BasisPoints,
    WorkspaceBudgetAllocationReason Reason);

public enum WorkspaceBudgetPlanIssueKind { InsufficientBudget }

public sealed record WorkspaceBudgetPlanIssue(
    WorkspaceBudgetPlanIssueKind Kind,
    WorkspaceBudgetAllocationSource Source,
    int MinimumBasisPoints);

public sealed record WorkspaceBudgetPlanResult(
    WorkspaceBudgetAllocation[] Allocations,
    WorkspaceBudgetPlanIssue? Issue);
