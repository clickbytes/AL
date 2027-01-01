namespace AL.Workspaces;

public static class WorkspaceBudgetPlanner
{
    public static WorkspaceBudgetPlanResult Plan(IReadOnlyList<WorkspaceBudgetScreen> screens,
        WorkspaceBudget policy, int? defaultTerminalCpuBasisPoints, int maximumTerminalCpuBasisPoints,
        WorkspaceBudgetAllocationSource defaultSource)
    {
        ArgumentNullException.ThrowIfNull(screens);
        ArgumentNullException.ThrowIfNull(policy);

        var terminals = screens.SelectMany(screen => screen.Terminals).Distinct().ToArray();
        if (policy.SessionCpu is int sessionLimit && terminals.Length > 0 && sessionLimit < terminals.Length)
            return Insufficient(WorkspaceBudgetAllocationSource.Session, terminals.Length);
        foreach (var screen in screens)
        {
            if (policy.Screens.TryGetValue(screen.Id, out var screenLimit))
            {
                var screenTerminals = screen.Terminals.Distinct().Count();
                if (screenTerminals > 0 && screenLimit < screenTerminals)
                    return Insufficient(WorkspaceBudgetAllocationSource.Screen, screenTerminals);
            }
        }

        var limits = new Dictionary<WorkspaceSessionLink, int>();
        var reasons = new Dictionary<WorkspaceSessionLink, WorkspaceBudgetAllocationReason>();
        if (policy.SessionCpu is int total)
            Share(screens.SelectMany(screen => screen.Terminals), total, WorkspaceBudgetAllocationSource.Session);
        foreach (var screen in screens)
            if (policy.Screens.TryGetValue(screen.Id, out var value))
                Share(screen.Terminals, value, WorkspaceBudgetAllocationSource.Screen);

        var planned = new Dictionary<WorkspaceSessionLink, int?>();
        foreach (var terminal in terminals)
        {
            var ceiling = limits.GetValueOrDefault(terminal, maximumTerminalCpuBasisPoints);
            // Without an override or a share the default applies, and that can be no limit at all.
            int? requested = policy.Terminals.TryGetValue(terminal, out var own) ? own
                : limits.TryGetValue(terminal, out var shared) ? shared : defaultTerminalCpuBasisPoints;
            var inherited = reasons.GetValueOrDefault(terminal) ??
                new WorkspaceBudgetAllocationReason(defaultSource);
            if (policy.Terminals.ContainsKey(terminal))
                reasons[terminal] = requested > ceiling
                    ? new WorkspaceBudgetAllocationReason(WorkspaceBudgetAllocationSource.Terminal, inherited)
                    : new WorkspaceBudgetAllocationReason(WorkspaceBudgetAllocationSource.Terminal);
            else
                reasons[terminal] = inherited;
            planned[terminal] = requested is { } value ? Math.Min(ceiling, value) : null;
        }

        return new(planned.Select(item => new WorkspaceBudgetAllocation(item.Key, item.Value, reasons[item.Key]))
            .ToArray(), null);

        void Share(IEnumerable<WorkspaceSessionLink> members, int budget, WorkspaceBudgetAllocationSource source)
        {
            var unique = members.Distinct()
                .OrderBy(link => link.OwnerGeneration)
                .ThenBy(link => link.SessionId)
                .ToArray();
            for (var index = 0; index < unique.Length; index++)
            {
                var terminal = unique[index];
                var ceiling = limits.GetValueOrDefault(terminal, maximumTerminalCpuBasisPoints);
                var share = budget / unique.Length + (index < budget % unique.Length ? 1 : 0);
                if (!reasons.ContainsKey(terminal) || share <= ceiling)
                    reasons[terminal] = new WorkspaceBudgetAllocationReason(source,
                        HostCapApplied: share > maximumTerminalCpuBasisPoints);
                limits[terminal] = Math.Min(ceiling, share);
            }
        }

        WorkspaceBudgetPlanResult Insufficient(WorkspaceBudgetAllocationSource source, int minimum) =>
            new([], new WorkspaceBudgetPlanIssue(WorkspaceBudgetPlanIssueKind.InsufficientBudget, source, minimum));
    }
}
