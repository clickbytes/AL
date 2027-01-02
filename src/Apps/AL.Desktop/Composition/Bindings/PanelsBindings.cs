using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class PanelsBindings(TerminalWindow ui)
{
    private DockController WorkspaceDock => field ??= new(ui.Toolbar.sides, ui.tools, ui.Seen, ui.Navigate, ui.Dialogs, ui.Phases, ui.LayoutUpdates,
        () => ui.IsVisible && ui.WindowState != WindowState.Minimized, ui.Toolbar.SetInspector, () => ui.surfaces.DockPageChanged());

    internal WorkspaceToolDock rightDock => WorkspaceDock.View;
    internal int dockWidth { get => WorkspaceDock.Width; set => WorkspaceDock.Width = value; }
    internal bool dockPeek { get => WorkspaceDock.Peek; set => WorkspaceDock.Peek = value; }
    internal bool DetailsVisible => WorkspaceDock.DetailsVisible;

    private DockFileActions DockFileTools => field ??= new(ui.tools, ui.Dialogs, ui.Notices, ui.paneState,
        () => ui.FileTools.ShowingFiles, OpenFiles, ShowDock, () => ShowsDockTool(DockToolIds.Files),
        (path, current) => FilesActions.PreviewAsync(ui.Dialogs, new(path), current), FileToolsBindings.LocationFailure,
        () => AppearanceUiBindings.RemoteLocationBlocker(ui.PaneUi.ActiveController) is null);
    private void OpenFiles()
    {
        if (ui.settings.Current.IsEnabled(DesktopFeature.Files)) ui.tools.Open(TerminalWindow.FilesPage);
    }

    internal DockFiles dockFiles => DockFileTools.View;
    internal void MoveFilesToDock(FilePanel source) => DockFileTools.MoveToDock(source);

    private DockProblems ProblemsTool => field ??= new(ui.paneState, ui.Seen, ui.controller, ui.Navigate, ui.Notices, ui.Seen,
        () => ShowsDockTool(DockToolIds.Problems), location => ui.AppearanceUi.UsePathAsync(location, ui.FileTools.OpenLocationAsync));

    private DockSessions SessionsTool => field ??= new(ui.controller, ui.Seen, ui.Services.Accounts, ui.Notices,
        ui.Explorer.OpenTerminalPlaces, ui.SessionsUi.OpenSessionCatalogAsync, HideNarrowDock, ui.Explorer.ShowTerminalAsync);

    private DockWatch WatchTool => field ??= new(ui.Seen, ui.parts.Tools.Ports.Watch, ui.FileTools.WatchTerminalAsync,
        () => ui.FileTools.watched is { } current ? new DockWatch.Entry(current.Label, current.Condition,
            () => ui.FileTools.GoToWatchedAsync(current)) : null, () => ui.FileTools.StopWatch(ui.FileTools.watched), HideNarrowDock);

    private void HideNarrowDock() { if (ui.Toolbar.narrow) ui.Toolbar.SetInspector(false); }
    private bool ShowsDockTool(string page) => !ui.closing && ui.Toolbar.inspectorDock.IsVisible && rightDock.Shows(page);

    internal WorkspaceToolDock BuildDock()
    {
        var colors = new FilesPalette(ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.Surface, ui.AppearanceUi.ThemeBackground, ui.AppearanceUi.ThemeSelected);
        var view = WorkspaceDock.Build(colors, DockTools(colors));
        ui.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.Window.IsVisibleProperty || change.Property == Avalonia.Controls.Window.WindowStateProperty) SyncDock();
        };
        ui.Closed += (_, _) => WorkspaceDock.Stop();
        return view;
    }

    // In the order of the tabs of a new window.
    private IDockTool[] DockTools(FilesPalette colors) =>
    [
        new DockTool(DockToolIds.Details, "Details", ui.Monitoring.inspectorView, WorkspaceIcon.Information),
        new DockTool(DockToolIds.Files, "Files", DockFileTools.Build(colors), WorkspaceIcon.FolderOpen, DockFileTools.Follow)
            { Cancelling = () => dockFiles.Panel.TryDismiss() },
        new DockTool(DockToolIds.Problems, "Problems", ProblemsTool.Build(colors), WorkspaceIcon.Failure, ProblemsTool.Refresh)
            { Place = DockPlace.Beside },
        new DockTool(DockToolIds.Sessions, "Sessions", SessionsTool.Build(colors), WorkspaceIcon.Sessions,
            SessionsTool.Refresh),
        new DockTool(DockToolIds.Watch, "Watch", WatchTool.Build(colors), WorkspaceIcon.Eye, RefreshDockWatch),
        new DockTool(DockToolIds.Assistant, "AL", BuildDockAssistant())
            { PreferredWidth = 380, Place = DockPlace.Alone, Cancelling = () => ui.AssistantUi.assistant?.CancelPending() == true }
    ];

    private ScrollViewer BuildDockAssistant()
    {
        var viewport = DockAssistantViewport.Create(ui.AssistantUi.BuildAssistantPage(), out var host);
        ui.AssistantUi.assistantDockHost = host;
        return viewport;
    }
    internal void RefreshDockWatch() => WatchTool.Refresh();
    internal void ShowDock(string page) => WorkspaceDock.ShowDock(page);
    internal void ShowAssistantDock() => ShowDock(DockToolIds.Assistant);
    internal void EscapeDock() => WorkspaceDock.EscapeDock();
    internal void SyncDock() => WorkspaceDock.SyncDock();
    internal WorkspaceDockSnapshot? CaptureDock() => WorkspaceDock.CaptureDock();
    internal void RestoreDock(WorkspaceDockSnapshot saved) => WorkspaceDock.RestoreDock(saved);
    internal void FocusRightDock() => WorkspaceDock.FocusRightDock();

    private StatusBarPresenter InputBar => field ??= new(ui.statusBar, ui.Notices, ui.controller, ui.Seen,
        ui.Explorer.TerminalsInBackground, ui.Refresh);

    internal void ConnectStatusBar()
    {
        InputBar.Bind(ui.InputUi.Shortcuts, () => ui.AssistantUi.QuickAskVisible, () => ui.AssistantUi.DismissQuickAsk(),
            () => ui.InputUi.CommandsAvailable && !ui.palette.IsVisible && !ui.alcPanel.IsVisible && !ui.search.IsVisible,
            ui.AssistantUi.OpenAssistantAsync, ui.ShowBackgroundTerminalsAsync);
        ui.Activated += (_, _) => InputBar.Refresh();
    }
    internal void ShowInputDestination(string? destination) => InputBar.ShowDestination(destination);
    internal void RefreshStatusBar() => InputBar.Refresh();
    internal Task ReconnectAsync() => InputBar.ReconnectAsync();
}
