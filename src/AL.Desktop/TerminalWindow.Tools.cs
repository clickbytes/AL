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
    private bool narrow;
    private bool overviewRequested;
    private bool inspectorRequested;
    private bool preferInspector;
    private Action reflowSides = null!;

    private Grid BuildWorkspaceBody(Grid pane)
    {
        var body = new Grid { Children = { pane, tools, sidebar, inspectorDock } };
        tools.FocusRequested += RestoreWorkspaceFocus;
        tools.Register("Resources", resourcesPage);
        tools.Register("Settings", BuildSettingsView());
        tools.Register("Layouts", BuildLayoutsView());
        tools.Register("Sessions", BuildSessionCatalog());
        tools.Changed += () =>
        {
            search.Dismiss(false);
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            if (tools.Current == "Settings") RefreshSettingsView();
            if (tools.Current == "Layouts") RefreshLayoutsView();
            if (tools.Current == "Sessions") _ = catalogView.RefreshAsync();
            if (tools.IsVisible && narrow)
            {
                overviewRequested = inspectorRequested = false;
                reflowSides();
            }
            pane.IsEnabled = !tools.IsVisible;
            pane.IsHitTestVisible = !tools.IsVisible;
            pane.Opacity = tools.IsVisible ? 0 : 1;
            entries = null;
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
            narrow = body.Bounds.Width <= 760;
            sidebar.Width = narrow ? 260 : 216;
            inspectorDock.Width = narrow ? 260 : 232;
            sidebar.IsVisible = overviewRequested && (!narrow || !inspectorRequested || !preferInspector);
            inspectorDock.IsVisible = inspectorRequested && (!narrow || !overviewRequested || preferInspector);
            inspectButton.Background = inspectorDock.IsVisible ? ThemeSelected : Brushes.Transparent;
            pane.Margin = tools.Margin = narrow ? default : new Thickness(
                sidebar.IsVisible ? sidebar.Width : 0, 0, inspectorDock.IsVisible ? inspectorDock.Width : 0, 0);
            SyncResourceTarget();
        }
        reflowSides = Reflow;
        body.SizeChanged += (_, _) => Reflow();
        return body;
    }

    private void OpenWorkspaceTool(string tool)
    {
        switch (tool)
        {
            case "Settings": _ = OpenSettingsAsync(); return;
            case "Layouts": _ = OpenMainLayoutAsync(); return;
            case "Sessions":
            case "Resources": tools.Open(tool); break;
        }
    }

    private void SetInspector(bool visible)
    {
        inspectorRequested = visible;
        preferInspector = visible;
        reflowSides();
    }
}
