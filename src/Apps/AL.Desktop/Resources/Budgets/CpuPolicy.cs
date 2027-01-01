using System.Data.Common;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>A saved CPU policy and the project's optional default, read together for one decision.</summary>
internal sealed record CpuPolicy(WorkspaceBudget Policy, int? ProjectCpu)
{
    internal CpuAllocation[] Plan(BudgetScreen[] screens, int? defaultCpu) =>
        CpuBudgetPlanner.Plan(screens, Policy, ProjectCpu ?? defaultCpu, ProjectCpu is null
            ? WorkspaceBudgetAllocationSource.Settings : WorkspaceBudgetAllocationSource.Project);

    // Reconcile only the terminals covered by a saved policy, except when the project default just changed.
    internal CpuAllocation[] Changes(BudgetScreen[] screens, int? defaultCpu, bool refreshing)
    {
        if (ProjectCpu is not null || refreshing) return Plan(screens, defaultCpu);
        if (Policy.SessionCpu is null && Policy.Screens.Count == 0 && Policy.Terminals.Count == 0) return [];
        var scoped = screens.Where(s => Policy.SessionCpu.HasValue || Policy.Screens.ContainsKey(s.Id))
            .SelectMany(s => s.Terminals).Concat(Policy.Terminals.Keys).ToHashSet();
        return Plan(screens, defaultCpu).Where(a => scoped.Contains(a.Terminal)).ToArray();
    }

    internal static bool Failure(Exception ex) =>
        ex is IOException or DbException or InvalidDataException or InvalidOperationException or ArgumentException or
            UnauthorizedAccessException or FormatException;
}
