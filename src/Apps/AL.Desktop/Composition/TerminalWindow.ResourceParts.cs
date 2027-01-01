using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ResourceParts ResourceTools => parts.Terminals.Resources;
    private SessionInspectorView inspectorView => ResourceTools.Inspector;

    private void ConfigureResources()
    {
        parts.Terminals.BindBudgets(Seen, settings, Services.Stores, CaptureMainWindow, ReloadResources);
        var resources = parts.Terminals.BindResources(Context, () => DetailsVisible, OpenTerminalPlaces,
            PalettePaneLabel, () => ShowDock(DockToolIds.Details), RefreshFooterMetrics);
        resources.Page.Bind(resources.Monitor.Reload, resources.Monitor.Sync, OpenBudgetsAsync, ReconnectAsync,
            () => NewTabAsync(), ShowTerminalAsync, resources.Monitor.Apply);
    }

    private SessionController? ResourceHolder(Guid session) => ResourceTools.Focus.Holder(session);
    private void SyncResourceTarget() => ResourceTools.Monitor.Sync();
    private void ReloadResources() => ResourceTools.Monitor.Reload();
    private void UpdateInspectorSummary() => ResourceTools.Monitor.Summary();
    private void ShowResourcesHost() => ResourceTools.Page.ShowHost();
    private void UpdateResourcesPage() => ResourceTools.Page.Update();
    private Task OpenResourcesAtAsync(Guid? terminal) => ResourceTools.Page.OpenAsync(terminal);
    private Task<string> ShowResourcesAsync(Guid view) =>
        ResourceTools.Monitor.ShowAsync(view, ActiveViewId, () => SetInspector(true));
    private void ShowPaneResources(Guid pane, Control anchor, ResourceHistoryMetric metric = ResourceHistoryMetric.Cpu,
        bool openAbove = false) => ResourceTools.Monitor.Popup.Show(pane, anchor, metric, openAbove);
}
