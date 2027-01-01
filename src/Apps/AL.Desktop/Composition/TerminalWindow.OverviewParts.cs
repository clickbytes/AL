using AL.Commands;
using AL.Session.Contracts;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private (IOpenWindow Window, Guid Screen, Guid Pane)? FindSessionView(Guid session) =>
        Context.Windows.Find(session);

    private static MenuItem RenameItem(string label, Func<Task> action) => ExplorerMenus.Item(label, action);

    private Task RenameSessionAsync() => parts.Sessions.SessionName.RenameAsync(
        () => PreferenceWindows().Select(window => (window.Workspace, window.Context.Layout)),
        RenameOpenSession, id => catalogView.RefreshAsync(id), IsMainSnapshotFailure);

    private Task RenameNodeAsync(Guid screen, Guid? pane) =>
        parts.Sessions.Explorer.NodeName.RenameAsync(screen, pane, RefreshPaneNames, RefreshInputTarget);

    private void BindExplorer()
    {
        var projects = new ExplorerProjects(id => NewSessionAsync(id), id => OpenAgentHistoryAsync(id),
            SetProjectFolderAsync, id => ChangeProjectFolderAsync(id, null), id => projectFolders.ContainsKey(id),
            RenameProjectAsync, EditProjectCpuAsync, DeleteProjectAsync);
        var membership = new ExplorerMembership(SessionTabMenu, () => projectCatalog is { Projects.Count: > 0 },
            () => ProjectFor(Workspace.Id) is not null, MoveSessionToProjectAsync, RemoveSessionFromProjectAsync);
        var menus = new ExplorerMenus(projects, membership, ScreenTabMenu);
        parts.Sessions.BindExplorer(Context, snapshotMap, screens, () => IsVisible, () =>
        {
            if (narrow && sidebar.IsVisible) ToggleOverview();
        }, menus, node => menus.RenameAsync(node, RenameSessionAsync, RenameNodeAsync));
    }

    private Task SelectOverviewNodeAsync(OverviewNode node) => parts.Sessions.Navigation.SelectAsync(node);

    private SessionOverviewView? sessionOverview;

    private Control BuildSessionOverview()
    {
        BindExplorer();
        var view = new SessionOverviewView(Text, Muted, ThemeSelected, ThemeBorder, Accent, ThemeAlert, agentBrushes)
        {
            TerminalAction = (row, action) => parts.Sessions.Actions.RunAsync(row, action, ShowTerminalAsync, EndActive),
            NewProject = NewProjectAsync,
            EndBackground = EndBackgroundTerminalsAsync,
            OpenTool = tool => _ = OpenWorkspaceToolAsync(tool)
        };
        parts.Sessions.Inventory.Attach(view, RefreshProjectsAsync);
        Opened += (_, _) => _ = RefreshProjectsAsync();
        return sessionOverview = view;

        async Task EndActive()
        {
            var outcome = await RunWorkspaceActionAsync(CapabilityRegistry.EndSession, ActiveViewId);
            if (!closing) ShowCommandResult(outcome);
        }
    }

    private void RefreshSessionOverview(IReadOnlyList<SessionInfo> sessions, SessionController? activePanel,
        Func<Guid, SessionController?>? findPanel = null) =>
        parts.Sessions.Inventory.Refresh(sessions, activePanel, findPanel);

    private Dictionary<Guid, TerminalPlace> OpenTerminalPlaces() => parts.Sessions.Tree.Places();

    private void UpdateScreenOverview()
    {
        if (sidebar.IsVisible) sessionOverview?.UpdateScreens(GroupExplorerProjects(parts.Sessions.Tree.Items()));
    }

    private void FocusSessionOverview() => sessionOverview?.FocusList();

    private Task ShowTerminalAsync(Guid session) => parts.Sessions.Actions.ShowTerminalAsync(session, SelectAsync);

    private Task<bool> ShowTerminalPreviewAsync(SessionOverviewRow row, TerminalFrame frame) =>
        OverviewPreview.ShowAsync(Dialogs, Muted, Bounds.Height, row, frame);
}
