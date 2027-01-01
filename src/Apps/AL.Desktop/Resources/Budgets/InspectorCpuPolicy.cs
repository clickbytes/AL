using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Shows and checks limits for exactly the selected terminal, even while the policy is being read.</summary>
internal sealed class InspectorCpuPolicy(IWindowLife life, BudgetWorkspace budgets, INotices notices,
    Func<ResourceSelection> selection, Func<bool> visible, Action<string> show)
{
    private long revision;

    internal void Clear() => revision++;

    internal async Task ShowAsync(ResourceTarget target)
    {
        var request = ++revision;
        bool Current() => revision == request && !life.Ending && visible() && selection().Target == target;
        string label;
        try
        {
            var policy = await budgets.ReadAsync(budgets.Id);
            if (!Current()) return;
            var live = budgets.Current();
            var link = new WorkspaceSessionLink(target.Generation, target.Session);
            var allocation = live is null ? null : policy.Plan(live.Screens, budgets.DefaultBudgetCpu)
                .SingleOrDefault(a => a.Terminal == link);
            label = allocation is null ? "Saved policy unavailable"
                : await OwnLimits.KeepsAsync(live!, link, allocation.BasisPoints)
                    ? "Saved policy · keeps its own limit"
                    : $"Saved policy · {allocation.Source} · {ResourceFormatting.CpuCap(allocation.BasisPoints)}";
        }
        catch (Exception ex) when (CpuPolicy.Failure(ex)) { label = $"Saved policy unavailable · {ex.Message}"; }
        if (Current()) show(label);
    }

    internal async Task ApplyAsync(ResourcePresenter samples, ResourceTarget target, TerminalJobLimits limits)
    {
        if (life.Ending) return;
        try
        {
            await budgets.RequireAsync(new(target.Generation, target.Session), limits.CpuBasisPoints,
                () => selection().Target == target);
            if (!life.Ending && !samples.TryApply(target, limits))
                notices.Post("Terminal control changed. Check which window controls the terminal.", NoticeSeverity.Warning);
        }
        catch (Exception ex) when (CpuPolicy.Failure(ex))
        {
            if (!life.Ending) notices.Post($"Could not verify CPU policy. {ex.Message}", NoticeSeverity.Failure);
        }
    }
}
