using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private DockController WorkspaceDock => field ??= new(sides, tools, Seen, Navigate, Dialogs, Phases, LayoutUpdates,
        () => IsVisible && WindowState != WindowState.Minimized, SetInspector, () => surfaces.DockPageChanged());
    private WorkspaceToolDock rightDock => WorkspaceDock.View;
    private int dockWidth { get => WorkspaceDock.Width; set => WorkspaceDock.Width = value; }
    private bool dockPeek { get => WorkspaceDock.Peek; set => WorkspaceDock.Peek = value; }
    private bool DetailsVisible => WorkspaceDock.DetailsVisible;

    private DockFileActions DockFileTools => field ??= new(tools, Dialogs, Notices, paneState,
        () => ShowingFiles, () => tools.Open(FilesPage), ShowDock, () => ShowsDockTool(DockToolIds.Files),
        (path, current) => FilesActions.PreviewAsync(Dialogs, new(path), current), LocationFailure,
        () => RemoteLocationBlocker(ActiveController) is null);
    private DockFiles dockFiles => DockFileTools.View;
    private void MoveFilesToDock(FilePanel source) => DockFileTools.MoveToDock(source);

    private DockProblems ProblemsTool => field ??= new(paneState, Seen, controller, Navigate, Notices, Seen,
        () => ShowsDockTool(DockToolIds.Problems), location => UsePathAsync(location, OpenLocationAsync));
    private DockSessions SessionsTool => field ??= new(controller, Seen, Services.Accounts, Notices,
        OpenTerminalPlaces, OpenSessionCatalogAsync, HideNarrowDock, ShowTerminalAsync);
    private DockWatch WatchTool => field ??= new(Seen, parts.Tools.Ports.Watch, WatchTerminalAsync,
        () => watched is { } current ? new DockWatch.Entry(current.Label, current.Condition,
            () => GoToWatchedAsync(current)) : null, () => StopWatch(watched), HideNarrowDock);

    private void HideNarrowDock() { if (narrow) SetInspector(false); }
    private bool ShowsDockTool(string page) => !closing && inspectorDock.IsVisible && rightDock.Shows(page);

    private WorkspaceToolDock BuildDock()
    {
        var colors = new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected);
        var view = WorkspaceDock.Build(colors, DockTools(colors));
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty || change.Property == WindowStateProperty) SyncDock();
        };
        Closed += (_, _) => WorkspaceDock.Stop();
        return view;
    }

    // In the order of the tabs of a new window.
    private IDockTool[] DockTools(FilesPalette colors) =>
    [
        new DockTool(DockToolIds.Details, "Details", inspectorView, WorkspaceIcon.Information),
        new DockTool(DockToolIds.Files, "Files", DockFileTools.Build(colors), WorkspaceIcon.FolderOpen, DockFileTools.Follow),
        new DockTool(DockToolIds.Problems, "Problems", ProblemsTool.Build(colors), WorkspaceIcon.Failure, ProblemsTool.Refresh)
            { Place = DockPlace.Beside },
        new DockTool(DockToolIds.Sessions, "Sessions", SessionsTool.Build(colors), WorkspaceIcon.Sessions,
            SessionsTool.Refresh),
        new DockTool(DockToolIds.Watch, "Watch", WatchTool.Build(colors), WorkspaceIcon.Eye, RefreshDockWatch),
        new DockTool(DockToolIds.Assistant, "AL", BuildDockAssistant())
            { PreferredWidth = 380, Place = DockPlace.Alone, Cancelling = () => assistant?.CancelPending() == true }
    ];

    private ScrollViewer BuildDockAssistant()
    {
        var viewport = DockAssistantViewport.Create(BuildAssistantPage(), out var host);
        assistantDockHost = host;
        return viewport;
    }

    private void RefreshDockWatch() => WatchTool.Refresh();
    private void ShowDock(string page) => WorkspaceDock.ShowDock(page);
    private void ShowAssistantDock() => ShowDock(DockToolIds.Assistant);
    private void EscapeDock() => WorkspaceDock.EscapeDock();
    private void SyncDock() => WorkspaceDock.SyncDock();
    private WorkspaceDockSnapshot? CaptureDock() => WorkspaceDock.CaptureDock();
    private void RestoreDock(WorkspaceDockSnapshot saved) => WorkspaceDock.RestoreDock(saved);
    private void FocusRightDock() => WorkspaceDock.FocusRightDock();
}
