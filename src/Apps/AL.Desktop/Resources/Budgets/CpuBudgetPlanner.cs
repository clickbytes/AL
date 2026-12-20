using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record BudgetScreen(Guid Id, string Title, WorkspaceSessionLink[] Terminals, int Missing);

internal sealed record CpuAllocation(WorkspaceSessionLink Terminal, int BasisPoints)
{
    internal string Source { get; init; } = "";
}

// Calculate each independent ceiling over unique terminal identities. A view shared between
// screens uses the tightest ceiling and consumes a single share of the session budget.
internal static class CpuBudgetPlanner
{
    internal static CpuAllocation[] Plan(IReadOnlyList<BudgetScreen> screens, WorkspaceBudget policy,
        int defaultTerminalCpuBasisPoints = TerminalResourceSnapshot.DefaultCpuBasisPoints,
        string defaultSource = "Settings")
    {
        var limits = new Dictionary<WorkspaceSessionLink, int>();
        var sources = new Dictionary<WorkspaceSessionLink, string>();
        if (policy.SessionCpu is int total) Share(screens.SelectMany(s => s.Terminals), total, "Session");
        foreach (var screen in screens)
            if (policy.Screens.TryGetValue(screen.Id, out var value)) Share(screen.Terminals, value, "Screen");
        foreach (var member in screens.SelectMany(s => s.Terminals).Distinct())
        {
            var ceiling = limits.GetValueOrDefault(member, TerminalResourceSnapshot.CpuPolicyMaxBasisPoints);
            var requested = policy.Terminals.GetValueOrDefault(member, limits.GetValueOrDefault(member, defaultTerminalCpuBasisPoints));
            var inherited = sources.GetValueOrDefault(member, defaultSource);
            sources[member] = policy.Terminals.ContainsKey(member)
                ? requested > ceiling ? $"Terminal · capped by {inherited}" : "Terminal"
                : inherited;
            limits[member] = Math.Min(ceiling, requested);
        }
        return limits.Select(item => new CpuAllocation(item.Key, item.Value) { Source = sources[item.Key] }).ToArray();

        void Share(IEnumerable<WorkspaceSessionLink> links, int budget, string source)
        {
            var members = links.Distinct().OrderBy(link => link.OwnerGeneration).ThenBy(link => link.SessionId).ToArray();
            if (members.Length == 0) return;
            if (budget < members.Length)
                throw new InvalidOperationException($"Allow at least 0.01% for each of the {members.Length} terminals.");
            for (int i = 0; i < members.Length; i++)
            {
                var member = members[i];
                var ceiling = limits.GetValueOrDefault(member, TerminalResourceSnapshot.CpuPolicyMaxBasisPoints);
                var share = budget / members.Length + (i < budget % members.Length ? 1 : 0);
                if (!sources.ContainsKey(member) || share <= ceiling)
                    sources[member] = share > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints ? $"{source} · host cap" : source;
                limits[member] = Math.Min(ceiling, share);
            }
        }
    }

    internal static BudgetScreen[] Describe(IEnumerable<WorkspaceWindowSnapshot> windows)
    {
        return windows.SelectMany(w => w.Tabs).Select((tab, index) =>
        {
            var panes = PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root).ToArray();
            return new BudgetScreen(tab.Id, tab.DisplayName ?? $"Screen {index + 1}",
                panes.Select(p => p.Session).OfType<WorkspaceSessionLink>().Distinct().ToArray(),
                panes.Count(p => p.Session is null));
        }).ToArray();
    }
}
