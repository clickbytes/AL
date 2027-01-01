using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Serializes automatic CPU limit changes for one workspace, including a refresh during a pending read.</summary>
internal sealed class InheritedCpuPolicy(IWindowLife life, INotices notices, Func<BudgetTarget?> capture,
    Func<Guid, Task<CpuPolicy>> read, Func<int?> defaultCpu, Func<BudgetTarget, CpuAllocation[], Task<CpuBudgetResult>> apply,
    Action reload)
{
    private (Guid Screen, WorkspaceSessionLink? Link)[]? lastCpuMembership;
    private bool checkingCpuMembership;
    private bool refreshProjectCpu;

    private long revision;

    internal void Invalidate()
    {
        revision++;
        lastCpuMembership = null;
    }

    internal void Refresh()
    {
        if (life.Ending) return;
        refreshProjectCpu = true;
        Invalidate();
        _ = CheckAsync();
        reload();
    }

    internal async Task CheckAsync()
    {
        if (life.Ending || checkingCpuMembership) return;
        checkingCpuMembership = true;
        try
        {
            while (!life.Ending)
            {
                // A workspace can have no open screens. Keep its refresh pending for the next snapshot.
                if (capture() is not { } target) return;
                var membership = target.Screens.OrderBy(s => s.Id)
                    .SelectMany(s => s.Terminals.OrderBy(t => t.OwnerGeneration).ThenBy(t => t.SessionId)
                        .Select(t => (s.Id, (WorkspaceSessionLink?)t)).Prepend((s.Id, null))).ToArray();
                if (!refreshProjectCpu && lastCpuMembership?.SequenceEqual(membership) == true) return;
                var request = revision;
                CpuPolicy policy;
                try { policy = await read(target.Id); }
                catch (Exception ex) when (request != revision && CpuPolicy.Failure(ex)) { continue; }
                if (life.Ending) return;
                // The policy or the layout may have changed during the read. Keep a pending project refresh
                // until that same layout is still present. The writer also checks all leases before applying.
                if (request != revision || !target.SameLayout(capture())) continue;
                var plan = policy.Changes(target.Screens, defaultCpu(), refreshProjectCpu);
                refreshProjectCpu = false;
                lastCpuMembership = membership;
                if (plan.Length == 0) continue;
                var result = await apply(target, plan);
                // A stale success no longer describes the workspace. A partial write still needs attention.
                if (!life.Ending && (request == revision || result.Severity is NoticeSeverity.Warning or NoticeSeverity.Failure))
                    notices.Post(result.Message, result.Severity);
            }
        }
        catch (Exception ex) when (CpuPolicy.Failure(ex))
        {
            if (!life.Ending) notices.Post($"Could not apply inherited CPU policy. {ex.Message}", NoticeSeverity.Failure);
        }
        finally
        {
            checkingCpuMembership = false;
        }
    }
}
