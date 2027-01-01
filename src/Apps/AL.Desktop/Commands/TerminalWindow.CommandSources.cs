using AL.Commands;

namespace AL.Desktop;

// What each source of commands runs in this window, and the order of the palette.
internal sealed partial class TerminalWindow
{
    private ICommandSource[] CommandSources()
    {
        var app = AppCommands();
        var window = WindowCommands();
        var screen = ScreenCommandsOfWindow();
        var pane = PaneCommands();
        var terminalCommands = TerminalCommands();
        var sessions = SessionsCommands();
        var settingsCommands = SettingsCommands();
        return
        [
            AssistantCommands(),
            Group("app.pages", app.Pages),
            Group("window.close", window.Close),
            Group("window.places", context => PlaceCommands(context.State)),
            Group("connections", context => ConnectionCommands(context.State)),
            Group("terminal.text", terminalCommands.Text),
            Group("tools", _ => ProductivityActions()),
            Group("agents.waiting", _ => [NextWaitingAgentCommand()]),
            Group("screen.new", screen.New),
            Group("sessions.catalog", sessions.Catalog),
            Group("window.sessionTabs", window.SessionTabs),
            Group("screen.selected", screen.Selected),
            Group("screen.close", screen.Close),
            Group("pane.background", pane.Background),
            Group("screen.reopen", screen.Reopen),
            Group("sessions.new", sessions.New),
            Group("sessions.contributed", sessions.Contributed),
            Group("sessions.accounts", sessions.Accounts),
            Group("screen.arrangement", screen.Arrangement),
            Group("window.surroundings", window.Surroundings),
            Group("settings.theme", settingsCommands.Theme),
            Group("settings.fields", settingsCommands.Fields),
            Group("projects", _ => ProjectCommands()),
            Group("app.resources", app.Resources),
            Group("app.details", app.Details),
            DockCommands(),
            Group("pane.layout", pane.Layout),
            Group("app.console", app.Console),
            Group("settings.shortcuts", settingsCommands.Shortcuts),
            Group("sessions.recovery", sessions.Recovery),
            Group("terminal.archives", terminalCommands.Archives),
            Group("sessions.layouts", sessions.Layouts),
            Group("window.new", window.NewWindow),
            Group("terminal.textSize", terminalCommands.TextSize),
            Group("app.logs", app.Logs),
            Group("app.notices", app.Notices),
            Group("terminal.fontSizes", terminalCommands.FontSizes),
            Group("app.extensions", app.Extensions),
            Group("app.reconnect", app.Reconnect),
            Group("terminal.background", terminalCommands.EndInBackground),
            Group("settings.launch", settingsCommands.Launch),
            Group("terminal.control", terminalCommands.Control),
            Group("pane.close", pane.Close),
            Group("terminal.running", terminalCommands.Running),
            Group("terminal.end", terminalCommands.End)
        ];

        static DelegatedCommands Group(string name, Func<CommandContext, IEnumerable<WorkspaceCommand>> commands) =>
            new(name, commands);
    }

    private AssistantCommandSource AssistantCommands() => new(new()
    {
        Ask = OpenAssistantAsync,
        AskInDock = OpenAssistantDockAsync,
        Configure = ConfigureAssistantAsync,
        ConfigureSpeech = () => ShowAssistantSettingsAsync(voiceFirst: true)
    });

    private AppCommandSource AppCommands() => new(new()
    {
        Home = () => tools.OpenAsync(WorkspaceToolHost.HomePage),
        AgentHistory = () => OpenAgentHistoryAsync(),
        Files = () => OpenWorkspaceToolAsync(FilesPage),
        Resources = () => OpenWorkspaceToolAsync("Resources"),
        Budgets = OpenBudgetsAsync,
        ToggleDetails = () => { if (!tools.IsVisible) SetInspector(!inspectorDock.IsVisible); },
        OpenConsole = OpenAlc,
        OpenLogs = UiFailureReporter.OpenLogFolderAsync,
        HasNotice = () => Notices.Current is not null,
        ShowNotices = () => statusBar.ShowHistory(Notices.History),
        DismissNotice = Notices.Dismiss,
        Extensions = () => registeredExtensions,
        ChooseExtensions = ChooseExtensionsAsync,
        Reconnect = ReconnectAsync
    });

    private WindowCommandSource WindowCommands() => new(new()
    {
        Close = RequestClose,
        Open = () => new TerminalWindow(false, WorkspaceContext.Create(), services: Services).Show(),
        SessionTabsShown = () => sessionTabs.IsVisible,
        ShowSessionTabs = visible => sessionTabs.IsVisible = visible,
        ToggleExplorer = ToggleOverview,
        ToggleFullScreen = ToggleFullScreen
    });

    private ScreenCommandSource ScreenCommandsOfWindow() => new(new()
    {
        OpeningBlocker = () => LaunchBlocker,
        Open = () => NewTabAsync(),
        Refuse = reason => Notify(reason, NoticeSeverity.Warning),
        ShellName = ShellChoiceName,
        Rename = RenameNodeAsync,
        RecoverTitle = RecoverScreenCommand,
        CanRecover = CanRecoverScreen,
        Recover = RecoverScreenAsync,
        Close = CloseScreenAsync,
        ReopenBlocker = () => ReopenBlocker,
        Reopen = ReopenClosedScreenAsync,
        Views = ScreenCommands
    });

    private PaneCommandSource PaneCommands() => new(new()
    {
        MoveToBackground = (screen, pane) => MoveToBackgroundAsync(screen, pane),
        VisibleTree = () => VisiblePaneTree,
        Focus = FocusVisiblePaneAsync,
        Resize = ResizePaneAsync,
        Zoom = TogglePaneZoomAsync,
        Equalize = EqualizePaneSplitsAsync,
        Handle = ActivePaneHandle,
        OtherScreens = OtherScreens,
        Split = SplitWorkspaceAsync,
        SwapWithNext = SwapWithNext,
        CloseTarget = () => CloseTarget,
        Close = (target, stillSelected) => CloseCurrentAsync(target, stillSelected),
        CloseShortcut = () => bindings.Text(WorkspaceActionIds.PaneClose)
    });

    private TerminalCommandSource TerminalCommands() => new(new()
    {
        View = () => ActiveTerminal,
        Owner = () => ActiveController,
        ToolPage = () => tools.IsVisible,
        Refuse = reason => Notify(reason, NoticeSeverity.Warning),
        Find = search.Open,
        FindLocations = FindLocationsAsync,
        Archive = ArchiveTerminalAsync,
        ViewArchive = ViewArchiveAsync,
        DeleteArchive = DeleteArchiveAsync,
        PaneLabel = PalettePaneLabel,
        ActiveView = () => ActiveViewId,
        Screen = () => displayedTab,
        ApplyTextSize = ApplyTextSizeAction,
        HasFontSizes = () => capabilities.Find(CapabilityRegistry.FontSize) is not null,
        SetFontSize = SetAlcFontSize
    }, new()
    {
        InBackground = TerminalsInBackground,
        EndInBackground = EndBackgroundTerminalsAsync,
        CanTakeControl = () => CanTakeControl,
        TakeControl = TakeAsync,
        Generation = () => ActiveController.Generation,
        Preview = PreviewPaletteTerminalAsync,
        Select = id => SelectAsync(id),
        Launch = NewTabAsync,
        CanLaunch = () => CanLaunch,
        OfferedShells = () => OfferedShells,
        ShellChoiceName = ShellChoiceName,
        ToolPage = () => tools.IsVisible,
        EndBlocker = view => ActionBlocker(CapabilityRegistry.EndSession, view)
    });

    private SessionsCommandSource SessionsCommands() => new(new()
    {
        Browse = OpenSessionCatalogAsync,
        Rename = RenameSessionAsync,
        Shown = () => OpenSessionWindows().Where(window => window.tabs.Views.Count > 0)
            .Select(window => window.Workspace.Id).ToHashSet(),
        Saved = () => SavedSessionNames.Current,
        OpenSaved = OpenFromHomeAsync,
        CanCreate = () => CanCreateWorkspace,
        Create = NewSessionAsync,
        Refuse = reason => Notify(reason, NoticeSeverity.Warning),
        Available = () => CommandsAvailable,
        Contributed = (view, blocker) => Contributed.Palette(view, blocker, ShowCommandResult).Select(WithSignInState),
        AddAccount = AddAgentAccountAsync,
        ManageAccounts = () => OpenSettingsTargetAsync(new SettingsTarget("agents")),
        SaveLayout = SaveMainLayoutAsync,
        Recover = OpenSessionRecoveryAsync,
        RecoverySettings = EditRecoverySettingsAsync,
        RestoreLayout = OpenSessionLayoutsAsync
    });

    private SettingsCommandSource SettingsCommands() => new(new()
    {
        HasThemes = () => HasThemeCapability,
        Open = OpenSettingsTargetAsync,
        OpenSettings = OpenSettingsAsync,
        CanNavigate = CanNavigateSettingsTarget,
        ChooseWindowTheme = ChooseTheme,
        DiscoverTools = ChooseCliAsync,
        ReviewSavedTool = ReviewSavedToolAsync
    });

    private DockCommandSource DockCommands() => new(new()
    {
        Tools = () => rightDock.Tools,
        Focus = FocusRightDock,
        Show = ShowDock
    });

    private bool CanNavigateSettingsTarget(SettingsTarget target) =>
        target.FieldId != "appearance.theme" || HasThemeCapability;
}
