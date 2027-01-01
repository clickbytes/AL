using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly WorkspaceToolHost tools;
    private readonly Border inspectorDock = new() { Name = "InspectorDock", IsVisible = false };
    private Button inspectButton = null!;
    private readonly WindowChromeState chromeState = new();
    private bool narrow => chromeState.Narrow;
    private Action reflowSides = null!;

    private Grid BuildWorkspaceBody(Grid pane)
    {
        var body = new Grid { Children = { pane, tools, sidebar, inspectorDock } };
        tools.Register(WorkspaceToolHost.HomePage, BuildHomePage(), RefreshHomeAsync);
        tools.Register("Sessions", BuildSessionCatalog(), () => catalogView.RefreshAsync(startupRecoveryWorkspace));
        tools.Register(AgentHistoryPage, BuildAgentHistory(), () => agentHistory.RefreshAsync());
        tools.RegisterOverlay(FilesPage, BuildFiles(), EnterFilesAsync);
        tools.Register("Resources", resourcesPage, () =>
        {
            resourceRow = ActiveController.Current?.Id;
            ShowResourcesHost();
            SyncResourceTarget();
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
            pane.Opacity = tools.IsVisible && !tools.IsOverlay ? 0 : 1;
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
        inspectorDock.Child = BuildDock();
        var rail = rightDock.Rail;
        body.Children.Add(rail);
        void Reflow()
        {
            var sides = chromeState.Reflow(body.Bounds.Width);
            sidebar.Width = narrow ? 260 : 216;
            sidebar.IsVisible = !ToolPageHidesExplorer && sides.Overview;
            rightDock.SetCompact(narrow || body.Bounds.Height < 430);
            var showDock = (!tools.IsVisible || tools.IsOverlay) && sides.Inspector;
            rail.IsVisible = showDock && !rightDock.Pinned;
            var railWidth = rail.IsVisible ? rail.Width : 0;
            var available = body.Bounds.Width - railWidth - (narrow || rail.IsVisible ? 32 : 350 + (sidebar.IsVisible ? sidebar.Width : 0));
            inspectorDock.Width = Math.Min(dockWidth, Math.Max(WorkspaceDockSnapshot.MinimumWidth, available));
            inspectorDock.Margin = new Thickness(0, 0, railWidth, 0);
            inspectorDock.IsVisible = showDock && (rightDock.Pinned || dockPeek);
            tools.ZIndex = tools.IsOverlay ? 1 : 0;
            overview.IsEnabled = !ToolPageHidesExplorer;
            inspectButton.IsEnabled = !tools.IsVisible;
            var reserved = rail.IsVisible ? railWidth : inspectorDock.IsVisible ? inspectorDock.Width : 0;
            pane.Margin = narrow ? default : new Thickness(sidebar.IsVisible ? sidebar.Width : 0, 0, reserved, 0);
            tools.Margin = tools.IsOverlay ? default : pane.Margin;
            SyncDock();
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
            case AgentHistoryPage: await OpenAgentHistoryAsync(); return;
            case ConnectionsPage: await OpenConnectionsAsync(); return;
            default: await tools.OpenAsync(tool); break;
        }
    }

    private void SetInspector(bool visible)
    {
        var returnFocus = !visible && inspectorDock.IsKeyboardFocusWithin;
        var changed = chromeState.InspectorRequested != visible;
        dockPeek = visible && !rightDock.Pinned;
        chromeState.RequestInspector(visible);
        reflowSides();
        if (dockPeek && !inspectorDock.IsKeyboardFocusWithin) rightDock.FocusTab();
        if (returnFocus) RestoreWorkspaceFocus();
        if (changed) MarkMainSnapshotDirty();
    }
}
