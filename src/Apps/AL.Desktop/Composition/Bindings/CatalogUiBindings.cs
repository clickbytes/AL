using AL.Commands;

namespace AL.Desktop;

internal sealed class CatalogUiBindings(TerminalWindow ui)
{
    internal CommandRegistry Registry => field ??= new(
        CommandOrder.Sources(AssistantCommands(), AppCommands(), WindowCommands(), ScreenCommandsOfWindow(),
            PaneCommands(), TerminalCommands(), SessionsCommands(), SettingsCommands(), DockCommands(),
            context => ui.InputUi.Places.Commands(context.State), context => ui.Programs.ConnectionEntries.Entries(context.State),
            _ => ui.FileTools.ProductivityActions(), _ => [ui.Agents.NextWaitingAgentCommand()], _ => ui.SessionsUi.ProjectCommands()),
        new DelegatedCommands("developer", _ => ui.Developer.DevCommands()), () => ui.InputUi.CommandsAvailable,
        ui.InputUi.Shortcuts.WithPaneShortcut, () => ui.settings.Current.Features);
    internal CommandDispatcher CommandDispatch => field ??= new(Registry, ui.InputUi.CommandContextNow, ui.InputUi.Scope, ui.Notices);

    internal IEnumerable<WorkspaceCommand> Commands() => CommandDispatch.Commands();
    internal Task RunCommandAsync(string id, string? variant = null) => CommandDispatch.TryRunAsync(id, variant);

    private AssistantCommandSource AssistantCommands() => new(new()
    {
        Ask = ui.AssistantUi.OpenAssistantAsync,
        AskInDock = ui.AssistantUi.OpenAssistantDockAsync,
        Configure = ui.AssistantUi.ConfigureAssistantAsync,
        ConfigureSpeech = () => ui.AssistantUi.ShowAssistantSettingsAsync(voiceFirst: true)
    });

    private AppCommandSource AppCommands() => new(new()
    {
        Home = () => ui.tools.OpenAsync(WorkspaceToolHost.HomePage),
        AgentHistory = () => ui.Agents.OpenAgentHistoryAsync(),
        Files = () => ui.Toolbar.OpenWorkspaceToolAsync(TerminalWindow.FilesPage),
        Resources = () => ui.Toolbar.OpenWorkspaceToolAsync("Resources"),
        Budgets = ui.Monitoring.OpenBudgetsAsync,
        ToggleDetails = () => { if (!ui.tools.IsVisible) ui.Toolbar.SetInspector(!ui.Toolbar.inspectorDock.IsVisible); },
        OpenConsole = ui.InputUi.OpenAlc,
        OpenLogs = UiFailureReporter.OpenLogFolderAsync,
        HasNotice = () => ui.Notices.Current is not null,
        ShowNotices = () => ui.statusBar.ShowHistory(ui.Notices.History),
        DismissNotice = ui.Notices.Dismiss,
        Extensions = () => ui.FileTools.registeredExtensions,
        ChooseExtensions = ui.FileTools.ChooseExtensionsAsync,
        Reconnect = ui.Panels.ReconnectAsync
    });

    private WindowCommandSource WindowCommands() => new(new()
    {
        Close = ui.CloseFromCommand,
        Open = () => new TerminalWindow(false, WorkspaceContext.Create(), services: ui.Services).Show(),
        SessionTabsShown = () => ui.TabBar.sessionTabs.IsVisible,
        ShowSessionTabs = visible => ui.TabBar.sessionTabs.IsVisible = visible,
        ToggleExplorer = ui.InputUi.ToggleOverview,
        ToggleFullScreen = ui.InputUi.ToggleFullScreen
    });

    private ScreenCommandSource ScreenCommandsOfWindow() => new(new()
    {
        OpeningBlocker = () => ui.InputUi.LaunchBlocker,
        Open = () => ui.ScreenUi.NewTabAsync(),
        Refuse = reason => ui.Notify(reason, NoticeSeverity.Warning),
        ShellName = ui.Programs.ShellChoiceName,
        Rename = ui.Explorer.RenameNodeAsync,
        RecoverTitle = SessionsUiBindings.RecoverScreenCommand,
        CanRecover = ui.SessionsUi.CanRecoverScreen,
        Recover = ui.SessionsUi.RecoverScreenAsync,
        Close = ui.ClosingScreens.CloseScreenAsync,
        ReopenBlocker = () => ui.Reopening.ReopenBlocker,
        Reopen = ui.Reopening.ReopenClosedScreenAsync,
        Views = ui.ScreenUi.ScreenCommands
    });

    private PaneCommandSource PaneCommands() => new(new()
    {
        MoveToBackground = (screen, pane) => ui.ClosingScreens.MoveToBackgroundAsync(screen, pane),
        VisibleTree = () => ui.PaneUi.VisiblePaneTree,
        Focus = ui.PaneUi.FocusVisiblePaneAsync,
        Resize = ui.PaneUi.ResizePaneAsync,
        Zoom = ui.PaneUi.TogglePaneZoomAsync,
        Equalize = ui.PaneUi.EqualizePaneSplitsAsync,
        Handle = ui.PaneUi.ActivePaneHandle,
        OtherScreens = ui.ScreenUi.OtherScreens,
        Split = ui.PaneUi.SplitWorkspaceAsync,
        SwapWithNext = ui.PaneUi.SwapWithNext,
        CloseTarget = () => ui.InputUi.CloseTarget,
        Close = (target, stillSelected) => target.CloseAsync(ui.tools, ui.paneState, stillSelected, ui.ClosingScreens.CloseActivePaneAsync),
        CloseShortcut = () => ui.InputUi.bindings.Text(WorkspaceActionIds.PaneClose)
    });

    private TerminalCommandSource TerminalCommands() => new(new()
    {
        View = () => ui.PaneUi.ActiveTerminal,
        Owner = () => ui.PaneUi.ActiveController,
        ToolPage = () => ui.tools.IsVisible,
        Refuse = reason => ui.Notify(reason, NoticeSeverity.Warning),
        Find = ui.search.Open,
        FindLocations = ui.AppearanceUi.FindLocationsAsync,
        Archive = ui.AppearanceUi.ArchiveTerminalAsync,
        ViewArchive = ui.AppearanceUi.ViewArchiveAsync,
        DeleteArchive = ui.AppearanceUi.DeleteArchiveAsync,
        PaneLabel = ui.InputUi.PalettePaneLabel,
        ActiveView = () => ui.InputUi.ActiveViewId,
        Screen = () => ui.PaneUi.displayedTab,
        ApplyTextSize = ui.parts.Commands.TextSize.Apply,
        HasFontSizes = () => AlcConsole.Capabilities.Find(CapabilityRegistry.FontSize) is not null,
        SetFontSize = ui.parts.Commands.TextSize.Set
    }, new()
    {
        InBackground = ui.Explorer.TerminalsInBackground,
        EndInBackground = ui.Explorer.EndBackgroundTerminalsAsync,
        CanTakeControl = () => ui.CanTakeControl,
        TakeControl = ui.ScreenUi.TakeAsync,
        Generation = () => ui.PaneUi.ActiveController.Generation,
        Preview = ui.InputUi.PreviewPaletteTerminalAsync,
        Select = id => ui.ScreenUi.SelectAsync(id),
        Launch = ui.ScreenUi.NewTabAsync,
        CanLaunch = () => ui.InputUi.CanLaunch,
        OfferedShells = () => ui.Programs.OfferedShells,
        ShellChoiceName = ui.Programs.ShellChoiceName,
        ToolPage = () => ui.tools.IsVisible,
        EndBlocker = view => ui.InputUi.Actions.Blocker(CapabilityRegistry.EndSession, view)
    });

    private SessionsCommandSource SessionsCommands() => new(new()
    {
        Browse = ui.SessionsUi.OpenSessionCatalogAsync,
        Rename = ui.Explorer.RenameSessionAsync,
        Shown = () => ui.TabBar.OpenSessionWindows().Where(window => window.Toolbar.tabs.Views.Count > 0)
            .Select(window => window.Workspace.Id).ToHashSet(),
        Saved = () => SavedSessionNames.Current,
        OpenSaved = ui.Landing.OpenFromHomeAsync,
        CanCreate = () => ui.InputUi.CanCreateWorkspace,
        Create = ui.SessionsUi.NewSessionAsync,
        Refuse = reason => ui.Notify(reason, NoticeSeverity.Warning),
        Available = () => ui.InputUi.CommandsAvailable,
        Contributed = (view, blocker) => ui.InputUi.Contributed.Palette(view, blocker, ui.InputUi.ShowCommandResult).Select(ui.Agents.WithSignInState),
        AddAccount = ui.Agents.AddAgentAccountAsync,
        ManageAccounts = () => ui.Options.OpenSettingsTargetAsync(new SettingsTarget("agents")),
        SaveLayout = ui.Saving.SaveMainLayoutAsync,
        Recover = ui.SessionsUi.OpenSessionRecoveryAsync,
        RecoverySettings = ui.SessionsUi.EditRecoverySettingsAsync,
        RestoreLayout = ui.SessionsUi.OpenSessionLayoutsAsync
    });

    private SettingsCommandSource SettingsCommands() => new(new()
    {
        Open = ui.Options.OpenSettingsTargetAsync,
        OpenSettings = ui.Options.OpenSettingsAsync,
        ChooseWindowTheme = ui.AppearanceUi.ChooseTheme,
        DiscoverTools = ui.Programs.ChooseCliAsync,
        ReviewSavedTool = ui.SessionsUi.ReviewSavedToolAsync
    });

    private DockCommandSource DockCommands() => new(new()
    {
        Tools = () => ui.Panels.rightDock.Tools,
        Focus = ui.Panels.FocusRightDock,
        Show = ui.Panels.ShowDock
    });
}
