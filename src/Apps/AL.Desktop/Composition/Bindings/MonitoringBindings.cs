using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class MonitoringBindings(TerminalWindow ui)
{
    internal BudgetWorkspace Budgets => ui.parts.Terminals.Budgets;
    internal BudgetWindow? budgetWindow => ui.parts.Terminals.BudgetPopup.Current;
    internal int? DefaultBudgetCpu => Budgets.DefaultBudgetCpu;
    internal Task OpenBudgetsAsync() => ui.parts.Terminals.BudgetPopup.OpenAsync(ui, ui.Dialogs, ui.brushes, ui.SessionsUi.OpenCatalogEntryAsync);

    internal BudgetTarget[] LiveBudgets() => Budgets.LiveBudgets();
    internal Task ReconcileCpuMembershipAsync() => Budgets.ReconcileAsync();
    internal void RefreshProjectCpuPolicy() => Budgets.Inherited.Refresh();
    internal Task<WorkspaceBudget> ReadWorkspaceCpuPolicyAsync(Guid workspace) => Budgets.ReadPolicyAsync(workspace);

    internal Task RequireLiveCpuWithinBudgetAsync(WorkspaceSessionLink terminal, int? basisPoints, Func<bool> stillTarget) =>
        Budgets.RequireAsync(terminal, basisPoints, stillTarget);

    private string? preferredDomain
    {
        get => ui.Programs.launchDefaults.Domain;
        set => ui.Programs.launchDefaults.Domain = value;
    }

    internal Task EditDomainLimitsAsync()
    {
        var scope = ui.InputUi.CaptureCommandTarget(ui.InputUi.ActiveViewId);
        return new DomainLimitsDialog(ui.controller, ui.Seen, ui.Dialogs, ui.Programs.launchDefaults, ui.brushes)
            .EditAsync(ui.PaneUi.ActiveController, () => ui.InputUi.CommandBlocker(scope) is null, ui.RequestedThemeVariant);
    }
    internal ResourceParts ResourceTools => ui.parts.Terminals.Resources;
    internal SessionInspectorView inspectorView => ResourceTools.Inspector;

    internal void ConfigureResources()
    {
        ui.parts.Terminals.BindBudgets(ui.Seen, ui.settings, ui.Services.Stores, ui.Saving.CaptureMainWindow, ReloadResources);
        var resources = ui.parts.Terminals.BindResources(ui.Context, () => ui.Panels.DetailsVisible, ui.Explorer.OpenTerminalPlaces,
            ui.InputUi.PalettePaneLabel, () => ui.Panels.ShowDock(DockToolIds.Details), ui.Options.RefreshFooterMetrics);
        resources.Page.Bind(resources.Monitor.Reload, resources.Monitor.Sync, OpenBudgetsAsync, ui.Panels.ReconnectAsync,
            () => ui.ScreenUi.NewTabAsync(), ui.Explorer.ShowTerminalAsync, resources.Monitor.Apply);
    }
    private SessionController? ResourceHolder(Guid session) => ResourceTools.Focus.Holder(session);
    internal void SyncResourceTarget() => ResourceTools.Monitor.Sync();
    internal void ReloadResources() => ResourceTools.Monitor.Reload();
    internal void UpdateInspectorSummary() => ResourceTools.Monitor.Summary();
    internal void ShowResourcesHost() => ResourceTools.Page.ShowHost();
    internal void UpdateResourcesPage() => ResourceTools.Page.Update();
    internal Task OpenResourcesAtAsync(Guid? terminal) => ResourceTools.Page.OpenAsync(terminal);

    internal Task<string> ShowResourcesAsync(Guid view) =>
        ResourceTools.Monitor.ShowAsync(view, ui.InputUi.ActiveViewId, () => ui.Toolbar.SetInspector(true));

    internal void ShowPaneResources(Guid pane, Control anchor, ResourceHistoryMetric metric = ResourceHistoryMetric.Cpu,
        bool openAbove = false) => ResourceTools.Monitor.Popup.Show(pane, anchor, metric, openAbove);
}
