using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceToolHost tools = null!;
    private readonly Border inspectorDock = new() { Name = "InspectorDock", IsVisible = false };
    private Button inspectButton = null!;
    private readonly WindowChromeState chromeState = new();
    private bool narrow => chromeState.Narrow;
    private Action reflowSides = null!;

    private Grid BuildWorkspaceBody(Grid pane)
    {
        var body = new Grid { Children = { pane, tools, sidebar, inspectorDock } };
        tools.Register(WorkspaceToolHost.HomePage, BuildAlHomePage(), () =>
        {
            RefreshAlHomePage();
            return Task.CompletedTask;
        });
        tools.Register("Sessions", BuildSessionCatalog(), () => catalogView.RefreshAsync(startupRecoveryWorkspace));
        tools.Register(AgentHistoryPage, BuildAgentHistory(), () => agentHistory.RefreshAsync());
        tools.Register("Resources", resourcesPage, () =>
        {
            SyncResourceTarget();
            return Task.CompletedTask;
        });
        tools.Register("Layouts", BuildLayoutsView(), () =>
        {
            RefreshLayoutsView();
            return Task.CompletedTask;
        });
        tools.Register(ConnectionsPage, BuildConnectionsView(), RefreshConnectionsAsync);
        tools.Register("Settings", BuildSettingsView(), () =>
        {
            RefreshSettingsView();
            settingsView?.OfferPerUserGitBash(PerUserShell.Find());
            return Task.CompletedTask;
        });
        tools.Changed += () =>
        {
            search.Dismiss(false);
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            reflowSides();
            pane.IsEnabled = !tools.IsVisible;
            pane.IsHitTestVisible = !tools.IsVisible;
            pane.Opacity = tools.IsVisible ? 0 : 1;
            navigation.Invalidate();
            Refresh();
            if (!tools.IsVisible) RestoreWorkspaceFocus();
        };
        sidebar.Name = "WorkspaceSidebar";
        sidebar.HorizontalAlignment = HorizontalAlignment.Left;
        inspectorDock.HorizontalAlignment = HorizontalAlignment.Right;
        inspectorDock.BorderBrush = sidebar.BorderBrush = ThemeBorder;
        sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        inspectorDock.BorderThickness = new Thickness(1, 0, 0, 0);
        inspectorDock.Background = Surface;
        inspectorDock.Child = inspectorView;
        void Reflow()
        {
            var sides = chromeState.Reflow(body.Bounds.Width);
            sidebar.Width = narrow ? 260 : 216;
            inspectorDock.Width = narrow ? 260 : 232;
            sidebar.IsVisible = !tools.IsVisible && sides.Overview;
            inspectorDock.IsVisible = !tools.IsVisible && sides.Inspector;
            overview.IsEnabled = inspectButton.IsEnabled = !tools.IsVisible;
            inspectButton.Background = inspectorDock.IsVisible ? ThemeSelected : Brushes.Transparent;
            pane.Margin = tools.Margin = narrow ? default : new Thickness(
                sidebar.IsVisible ? sidebar.Width : 0, 0, inspectorDock.IsVisible ? inspectorDock.Width : 0, 0);
            SyncResourceTarget();
        }
        reflowSides = Reflow;
        body.SizeChanged += (_, _) => Reflow();
        return body;
    }

    private async Task OpenWorkspaceToolAsync(string tool)
    {
        switch (tool)
        {
            case "Settings": await OpenSettingsAsync(); return;
            case "Layouts": await OpenMainLayoutAsync(); return;
            case AgentHistoryPage: await OpenAgentHistoryAsync(); return;
            case "Sessions":
            case "Resources": await tools.OpenAsync(tool); break;
        }
    }

    private void SetInspector(bool visible)
    {
        chromeState.RequestInspector(visible);
        reflowSides();
    }
}
