using AL.Commands;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private CommandRegistry Registry => field ??= new(
        CommandOrder.Sources(AssistantCommands(), AppCommands(), WindowCommands(), ScreenCommandsOfWindow(),
            PaneCommands(), TerminalCommands(), SessionsCommands(), SettingsCommands(), DockCommands(),
            context => Places.Commands(context.State), context => ConnectionEntries.Entries(context.State),
            _ => ProductivityActions(), _ => [NextWaitingAgentCommand()], _ => ProjectCommands()),
        new DelegatedCommands("developer", _ => DevCommands()), () => CommandsAvailable,
        Shortcuts.WithPaneShortcut);
    private CommandDispatcher CommandDispatch => field ??= new(Registry, CommandContextNow, Scope, Notices);

    private IEnumerable<WorkspaceCommand> Commands() => CommandDispatch.Commands();

    internal Task RunCommandAsync(string id, string? variant = null) => CommandDispatch.TryRunAsync(id, variant);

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
        Close = (target, stillSelected) => target.CloseAsync(tools, paneState, stillSelected, CloseActivePaneAsync),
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
        ApplyTextSize = parts.Commands.TextSize.Apply,
        HasFontSizes = () => AlcConsole.Capabilities.Find(CapabilityRegistry.FontSize) is not null,
        SetFontSize = parts.Commands.TextSize.Set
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
        EndBlocker = view => Actions.Blocker(CapabilityRegistry.EndSession, view)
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
        Open = OpenSettingsTargetAsync,
        OpenSettings = OpenSettingsAsync,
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
}
