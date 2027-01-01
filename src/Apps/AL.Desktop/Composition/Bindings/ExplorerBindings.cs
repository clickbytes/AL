using AL.Commands;
using AL.Session.Contracts;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class ExplorerBindings(TerminalWindow ui)
{
    private (IOpenWindow Window, Guid Screen, Guid Pane)? FindSessionView(Guid session) =>
        ui.Context.Windows.Find(session);
    private static MenuItem RenameItem(string label, Func<Task> action) => ExplorerMenus.Item(label, action);

    internal Task RenameSessionAsync() => ui.parts.Sessions.SessionName.RenameAsync(
        () => ui.Options.PreferenceWindows().Select(window => (window.Workspace, window.Context.Layout)),
        ui.TabBar.RenameOpenSession, id => ui.SessionsUi.catalogView.RefreshAsync(id), TerminalWindow.IsMainSnapshotFailure);

    internal Task RenameNodeAsync(Guid screen, Guid? pane) =>
        ui.parts.Sessions.Explorer.NodeName.RenameAsync(screen, pane, ui.PaneUi.RefreshPaneNames, ui.RefreshInputTarget);

    private void BindExplorer()
    {
        var projects = new ExplorerProjects(id => ui.SessionsUi.NewSessionAsync(id), id => ui.Agents.OpenAgentHistoryAsync(id),
            ui.SessionsUi.SetProjectFolderAsync, id => ui.SessionsUi.ChangeProjectFolderAsync(id, null), id => ui.SessionsUi.projectFolders.ContainsKey(id),
            ui.SessionsUi.RenameProjectAsync, ui.SessionsUi.EditProjectCpuAsync, ui.SessionsUi.DeleteProjectAsync);
        var membership = new ExplorerMembership(ui.TabBar.SessionTabMenu, () => ui.SessionsUi.projectCatalog is { Projects.Count: > 0 },
            () => ui.SessionsUi.ProjectFor(ui.Workspace.Id) is not null, ui.SessionsUi.MoveSessionToProjectAsync, ui.SessionsUi.RemoveSessionFromProjectAsync);
        var menus = new ExplorerMenus(projects, membership, ui.TabBar.ScreenTabMenu);
        ui.parts.Sessions.BindExplorer(ui.Context, ui.Saving.snapshotMap, ui.screens, () => ui.IsVisible, () =>
        {
            if (ui.Toolbar.narrow && ui.Toolbar.sidebar.IsVisible) ui.InputUi.ToggleOverview();
        }, menus, node => menus.RenameAsync(node, RenameSessionAsync, RenameNodeAsync));
    }
    private Task SelectOverviewNodeAsync(OverviewNode node) => ui.parts.Sessions.Navigation.SelectAsync(node);

    internal Control BuildSessionOverview()
    {
        BindExplorer();
        var view = new SessionOverviewView(ui.Text, ui.Muted, ui.AppearanceUi.ThemeSelected, ui.AppearanceUi.ThemeBorder, ui.Accent, ui.AppearanceUi.ThemeAlert, ui.TabBar.agentBrushes)
        {
            TerminalAction = (row, action) => ui.parts.Sessions.Actions.RunAsync(row, action, ShowTerminalAsync, EndActive),
            NewProject = ui.SessionsUi.NewProjectAsync,
            EndBackground = EndBackgroundTerminalsAsync,
            OpenTool = tool => _ = ui.Toolbar.OpenWorkspaceToolAsync(tool)
        };
        ui.parts.Sessions.Inventory.Attach(view, ui.SessionsUi.RefreshProjectsAsync);
        ui.Opened += (_, _) => _ = ui.SessionsUi.RefreshProjectsAsync();
        return ui.sessionOverview = view;

        async Task EndActive()
        {
            var outcome = await ui.InputUi.RunWorkspaceActionAsync(CapabilityRegistry.EndSession, ui.InputUi.ActiveViewId);
            if (!ui.closing) ui.InputUi.ShowCommandResult(outcome);
        }
    }

    internal void RefreshSessionOverview(IReadOnlyList<SessionInfo> sessions, SessionController? activePanel,
        Func<Guid, SessionController?>? findPanel = null) =>
        ui.parts.Sessions.Inventory.Refresh(sessions, activePanel, findPanel);
    internal Dictionary<Guid, TerminalPlace> OpenTerminalPlaces() => ui.parts.Sessions.Tree.Places();

    internal void UpdateScreenOverview()
    {
        if (ui.Toolbar.sidebar.IsVisible) ui.sessionOverview?.UpdateScreens(ui.SessionsUi.GroupExplorerProjects(ui.parts.Sessions.Tree.Items()));
    }
    internal void FocusSessionOverview() => ui.sessionOverview?.FocusList();
    internal Task ShowTerminalAsync(Guid session) => ui.parts.Sessions.Actions.ShowTerminalAsync(session, ui.ScreenUi.SelectAsync);

    internal Task<bool> ShowTerminalPreviewAsync(SessionOverviewRow row, TerminalFrame frame) =>
        OverviewPreview.ShowAsync(ui.Dialogs, ui.Muted, ui.Bounds.Height, row, frame);
    private TerminalOwners TerminalOwners => field ??= new(ui, ui.Workspace.Id, () => ui.OpenTerminalWindows());

    private BackgroundSessions BackgroundSessions => field ??= SessionParts.CreateBackground(ui.Context, TerminalOwners, () =>
    {
        ui.Panels.RefreshStatusBar();
        ui.Refresh();
    });

    internal Task<bool> ConfirmRunningTerminalsAsync(CancellationToken systemShutsDown) =>
        ui.parts.Sessions.Closing.ConfirmAsync(ui, ui.ClosesAsLastWindow, () => ui.FrameMembers,
            () => (ui.closesFrame ? ui.FrameMembers : [ui]).Select(window => window.FileTools.files.Copies), systemShutsDown);

    internal HashSet<Guid> OpenSessions() => TerminalOwners.OpenSessions();
    internal int TerminalsInBackground() => BackgroundSessions.Count();
    internal void BackgroundTerminalsChanged() => BackgroundSessions.Changed();
    internal Task EndBackgroundTerminalsAsync() => BackgroundSessions.EndAsync(ui.ClosingScreens.MayStartClose, value => ui.ClosingScreens.closingPanes = value);

    internal EndedPaneActions EndActions => field ??= new(ui.Context.Windows.Own, ui.Context.Identities, ui.ClosingScreens.ClosePaneAsync,
        (screen, pane, view) => ui.SessionsUi.ReconnectSavedSshAsync(screen, pane, view), ui.SessionsUi.ChooseSshProfileForPaneAsync,
        ui.SessionsUi.StartPaneAgentAsync, ui.SessionsUi.StartSingleSavedProfileAsync);

    internal EndedPanes Ended => field ??= SessionParts.CreateEnded(ui.Context, ui.ClosingScreens.panesClosing, ui.PaneUi.ScheduleExitedPane, EndActions,
        CreateEndedPane, ui.SessionsUi.ReplaceRecoveredPane, (screen, pane, view, binding) =>
            ui.SessionsUi.AddRecoveryActions(screen, pane, view, binding, ended: true));

    private Pane CreateEndedPane(WorkspacePane leaf, int? font)
    {
        var view = new Pane(leaf, ui.PaneUi.ActivateWorkspacePane, ui.AppearanceUi.committedTheme, ui.InputScopes, PaneAgents.Of(ui.Services));
        view.SetFontSize(font ?? ui.settings.TerminalFontSize, font.HasValue);
        ui.PaneUi.ConfigurePaneMenu(leaf, view);
        return view;
    }

    internal void ShowPaneEnd(Guid screen, Guid pane, SessionInfo session, Guid generation, SessionEnd? end,
        TerminalFrame? last) => Ended.ShowPaneEnd(screen, pane, session, generation, end, last);

    private Task<bool> ShowEarlyEndAsync(Guid screen, Guid pane, Guid session, Guid generation,
        bool closesByRule = true) => Ended.ShowEarlyEndAsync(screen, pane, session, generation, closesByRule);

    internal void KeepGoneTerminals(IReadOnlyList<SessionInfo> entries, bool connected) =>
        Ended.KeepGoneTerminals(entries, connected);

    internal EndedPaneBar EndedBar(Guid pane, Pane view, SessionInfo? session, EndedPane offer,
        string? destination) => EndActions.Bar(pane, view, session, offer, destination);
}
