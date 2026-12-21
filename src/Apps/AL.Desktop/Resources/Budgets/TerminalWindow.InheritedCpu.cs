using System.Data.Common;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private (Guid Screen, WorkspaceSessionLink? Link)[]? lastCpuMembership;
    private bool checkingCpuMembership;
    private bool refreshProjectCpu;

    private void RefreshProjectCpuPolicy()
    {
        refreshProjectCpu = true;
        lastCpuMembership = null;
        _ = CheckCpuMembershipAsync();
        ReloadResources();
    }

    private static WorkspaceProject? ReadBudgetProject(Guid workspace)
    {
        var catalog = WorkspaceStorage.Projects().Load();
        return catalog.Membership.TryGetValue(workspace, out var project)
            ? catalog.Projects.FirstOrDefault(entry => entry.Id == project) : null;
    }

    // Snapshot autosave coalesces split, move and restore operations. One window per
    // workspace reconciles its saved policy once the new layout can be captured.
    private async Task ReconcileCpuMembershipAsync()
    {
        var lead = OpenSessionWindows().FirstOrDefault(w => !w.closing && w.Workspace.Id == Workspace.Id);
        if (lead is null) return;
        if (lead != this) { await lead.CheckCpuMembershipAsync(); return; }
        await CheckCpuMembershipAsync();
    }

    private async Task CheckCpuMembershipAsync()
    {
        if (closing || checkingCpuMembership) return;
        checkingCpuMembership = true;
        try
        {
            while (!closing && CaptureBudgets(Workspace.Id).SingleOrDefault() is { } target)
            {
                var membership = target.Screens.OrderBy(s => s.Id)
                    .SelectMany(s => s.Terminals.OrderBy(t => t.OwnerGeneration).ThenBy(t => t.SessionId)
                        .Select(t => (s.Id, (WorkspaceSessionLink?)t)).Prepend((s.Id, null))).ToArray();
                if (!refreshProjectCpu && lastCpuMembership?.SequenceEqual(membership) == true) return;
                bool refreshing = refreshProjectCpu;
                refreshProjectCpu = false;
                var policy = await ReadWorkspaceCpuPolicyAsync(target.Id);
                var project = await Task.Run(() => ReadBudgetProject(target.Id));
                if (closing) return;
                lastCpuMembership = membership;
                bool projectApplies = project?.DefaultCpuBasisPoints is not null || refreshing;
                if (!projectApplies && policy.SessionCpu is null && policy.Screens.Count == 0 && policy.Terminals.Count == 0) return;
                var scoped = target.Screens.Where(s => policy.SessionCpu.HasValue || policy.Screens.ContainsKey(s.Id))
                    .SelectMany(s => s.Terminals).Concat(policy.Terminals.Keys).ToHashSet();
                var plan = CpuBudgetPlanner.Plan(target.Screens, policy, project?.DefaultCpuBasisPoints ?? DefaultBudgetCpu,
                    project?.DefaultCpuBasisPoints is null
                        ? WorkspaceBudgetAllocationSource.Settings : WorkspaceBudgetAllocationSource.Project)
                    .Where(a => projectApplies || scoped.Contains(a.Terminal)).ToArray();
                if (plan.Length == 0) return;
                var result = await ApplyBudgetAsync(target, plan, CancellationToken.None);
                if (!closing) controller.SetMessage(result);
            }
        }
        catch (Exception ex) when (IsCpuPolicyFailure(ex))
        {
            if (!closing) controller.SetMessage($"Could not apply inherited CPU policy. {ex.Message}");
        }
        finally
        {
            checkingCpuMembership = false;
            if (refreshProjectCpu && !closing) RefreshProjectCpuPolicy();
        }
    }

    private static Task<WorkspaceBudget> ReadWorkspaceCpuPolicyAsync(Guid workspace) =>
        Task.Run(() => WorkspaceStorage.Budgets().Load().GetValueOrDefault(workspace) ?? WorkspaceBudget.Empty);

    private static bool IsCpuPolicyFailure(Exception ex) =>
        ex is IOException or DbException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or FormatException;

    private bool ResourcePolicyVisible => inspectorDock.IsVisible || paneResourcesContent is not null;

    private async Task ShowSelectedCpuPolicyAsync(ResourceTarget target)
    {
        string label;
        try
        {
            var policy = await ReadWorkspaceCpuPolicyAsync(Workspace.Id);
            var project = await Task.Run(() => ReadBudgetProject(Workspace.Id));
            if (closing || !ResourcePolicyVisible || CurrentResourceSelection().Target != target) return;
            var live = CaptureBudgets(Workspace.Id).SingleOrDefault();
            var link = new WorkspaceSessionLink(target.Generation, target.Session);
            var allocation = live is null ? null : CpuBudgetPlanner.Plan(live.Screens, policy, project?.DefaultCpuBasisPoints ?? DefaultBudgetCpu,
                project?.DefaultCpuBasisPoints is null
                    ? WorkspaceBudgetAllocationSource.Settings : WorkspaceBudgetAllocationSource.Project)
                .SingleOrDefault(a => a.Terminal == link);
            label = allocation is null ? "Saved policy unavailable" :
                $"Saved policy · {allocation.Source} · {ResourceFormatting.Percent(allocation.BasisPoints)}";
        }
        catch (Exception ex) when (IsCpuPolicyFailure(ex)) { label = $"Saved policy unavailable · {ex.Message}"; }
        if (!closing && ResourcePolicyVisible && CurrentResourceSelection().Target == target)
        {
            inspectorView.ShowCpuPolicy(label);
            paneResourcesContent?.ShowPolicy(label);
        }
    }

    private async Task RequireLiveCpuWithinBudgetAsync(ResourceTarget target, int basisPoints)
    {
        var policy = await ReadWorkspaceCpuPolicyAsync(Workspace.Id);
        if (closing || CurrentResourceSelection().Target != target)
            throw new InvalidOperationException("The selected terminal changed.");
        if (policy.SessionCpu is null && policy.Screens.Count == 0) return;
        var live = CaptureBudgets(Workspace.Id).SingleOrDefault();
        var link = new WorkspaceSessionLink(target.Generation, target.Session);
        var ceilings = policy with { Terminals = new Dictionary<WorkspaceSessionLink, int>() };
        var cap = live is null ? null : CpuBudgetPlanner.Plan(live.Screens, ceilings, DefaultBudgetCpu,
            WorkspaceBudgetAllocationSource.Settings)
            .SingleOrDefault(a => a.Terminal == link);
        if (cap is null || basisPoints > cap.BasisPoints)
            throw new InvalidOperationException("The saved group budget limits this change. Review the session in Resources.");
    }

    private async Task ApplyScopedLiveCpuAsync(ResourceTarget target, int basisPoints)
    {
        try
        {
            await RequireLiveCpuWithinBudgetAsync(target, basisPoints);
            if (!samples.TryApply(target, basisPoints))
                controller.SetMessage("Session control changed. Check the current input owner.");
        }
        catch (Exception ex) when (IsCpuPolicyFailure(ex))
        {
            if (!closing) controller.SetMessage($"Could not verify CPU policy. {ex.Message}");
        }
    }
}
