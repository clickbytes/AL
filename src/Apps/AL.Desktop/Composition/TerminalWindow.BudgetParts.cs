using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private BudgetWorkspace Budgets => parts.Terminals.Budgets;
    private BudgetWindow? budgetWindow => parts.Terminals.BudgetPopup.Current;
    internal int? DefaultBudgetCpu => Budgets.DefaultBudgetCpu;
    internal Task OpenBudgetsAsync() => parts.Terminals.BudgetPopup.OpenAsync(this, Dialogs, brushes, OpenCatalogEntryAsync);
    internal BudgetTarget[] LiveBudgets() => Budgets.LiveBudgets();
    private Task ReconcileCpuMembershipAsync() => Budgets.ReconcileAsync();
    private void RefreshProjectCpuPolicy() => Budgets.Inherited.Refresh();
    private Task<WorkspaceBudget> ReadWorkspaceCpuPolicyAsync(Guid workspace) => Budgets.ReadPolicyAsync(workspace);
    private Task RequireLiveCpuWithinBudgetAsync(WorkspaceSessionLink terminal, int? basisPoints, Func<bool> stillTarget) =>
        Budgets.RequireAsync(terminal, basisPoints, stillTarget);

    private string? preferredDomain
    {
        get => launchDefaults.Domain;
        set => launchDefaults.Domain = value;
    }

    private Task EditDomainLimitsAsync()
    {
        var scope = CaptureCommandTarget(ActiveViewId);
        return new DomainLimitsDialog(controller, Seen, Dialogs, launchDefaults, brushes)
            .EditAsync(ActiveController, () => CommandBlocker(scope) is null, RequestedThemeVariant);
    }
}
