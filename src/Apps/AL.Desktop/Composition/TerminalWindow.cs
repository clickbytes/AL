using AL.Agents;
using AL.Commands;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia;

namespace AL.Desktop;

internal sealed class TerminalWindow : AlWindow, INoticeWindow, IEffectsWindow, IWorkspaceWindow, IAgentWindow, ITerminalPasteOwner, IWindowSnapshotParticipant
{
    internal ToolbarBindings Toolbar { get; }
    internal LandingBindings Landing { get; }
    internal ClosingScreensBindings ClosingScreens { get; }
    internal ReopeningBindings Reopening { get; }
    internal ExplorerBindings Explorer { get; }
    internal ProgramsBindings Programs { get; }
    internal AgentsBindings Agents { get; }
    internal AssistantUiBindings AssistantUi { get; }
    internal FileToolsBindings FileTools { get; }
    internal SessionsUiBindings SessionsUi { get; }
    internal MonitoringBindings Monitoring { get; }
    internal InputUiBindings InputUi { get; }
    internal CatalogUiBindings CatalogUi { get; }
    internal PanelsBindings Panels { get; }
    internal OptionsBindings Options { get; }
    internal DeveloperBindings Developer { get; }
    internal AppearanceUiBindings AppearanceUi { get; }
    internal TabBarBindings TabBar { get; }
    internal PaneUiBindings PaneUi { get; }
    internal ScreenUiBindings ScreenUi { get; }
    internal SavingBindings Saving { get; }
    internal readonly ThemeBrushes brushes = new();
    internal SolidColorBrush Surface => brushes.Surface;
    internal SolidColorBrush Text => brushes.Text;
    internal SolidColorBrush Muted => brushes.Muted;
    internal SolidColorBrush Accent => brushes.Accent;
    internal IDialogs Dialogs { get; }

    // The link to the session host. It attaches to no terminal: each pane has a connection of its own for that.
    internal readonly SessionController controller = new();
    internal readonly ExtensionHostService extensionHost = new();
    internal readonly TextBlock heading;
    private readonly WindowLifecycle lifecycle;
    internal readonly WindowNavigationState navigation = new();
    internal InputScopes InputScopes { get; }
    internal InputSurfaces surfaces = null!;
    internal readonly bool isDiagnostic;
    internal bool closing => Phases.IsClosing;
    internal WindowPhases Phases { get; } = new();

    /// <summary>What this window shares with the other windows of the process.</summary>
    internal AppServices Services { get; }
    public WorkspaceContext Workspace { get; }
    internal string? FirstScreenFolder { get; init; }
    bool IWorkspaceWindow.IsChangingLayout => Phases.IsChangingLayout;
    bool IWorkspaceWindow.IsClosing => closing;

    bool IWorkspaceWindow.CanBeReplaced => !closing && !controller.Busy && !Phases.IsChangingLayout &&
        Toolbar.tabs.Views.Count == 0;
    void IWorkspaceWindow.CloseReplaced() => Close();

    // An empty window, for example one that shows saved layouts, is not stored.
    bool IWorkspaceWindow.HoldsLayout => Saving.HasSavableLayout || Phases.IsReceivingScreens;

    // Without the host the profile of a pane is unknown, unless its terminal or a saved layout has said it.
    bool IWorkspaceWindow.CanCapture => controller.Connected || PaneUi.panes.All(pane =>
        pane.Value.Controller.Current is not null || PaneUi.restoredPaneBindings.ContainsKey(pane.Key));
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => Saving.CaptureForSave();
    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false,
        AppServices? services = null)
    {
        Services = services ?? (Application.Current as DesktopApp)?.Services ??
            throw new InvalidOperationException("A terminal window needs the services of its application.");
        Toolbar = new(this);
        Landing = new(this);
        ClosingScreens = new(this);
        Reopening = new(this);
        Explorer = new(this);
        Programs = new(this);
        Agents = new(this);
        AssistantUi = new(this);
        FileTools = new(this);
        SessionsUi = new(this);
        Monitoring = new(this);
        InputUi = new(this);
        CatalogUi = new(this);
        Panels = new(this);
        Options = new(this);
        Developer = new(this);
        AppearanceUi = new(this);
        TabBar = new(this);
        PaneUi = new(this);
        ScreenUi = new(this);
        Saving = new(this);
        lifecycle = new WindowLifecycle(Phases, FinishClosingAsync, () => Close(),
            () => Options.settingsView?.SubmitPendingText(), Explorer.ConfirmRunningTerminalsAsync);
        Dialogs = new WindowDialogs(this, () => AppearanceUi.shownTheme);
        InputScopes = new(() => closing || controller.Busy);
        Workspace = workspace;
        Seen = new(this);
        place = new WindowPlace(this, Seen, Phases, lifecycle.CloseAsync, () => !firstScreenPending &&
            Monitoring.budgetWindow is null && ((IWorkspaceWindow)this).CanBeReplaced, Seen);
        snapshotWriter = new WindowSnapshotWriter(this, Saving.QueueFolderWrite);
        isDiagnostic = diagnostic;
        ShowsHomeWithoutScreen = !diagnostic;
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        Background = Brush.Parse("#13171D");
        heading = Label("Terminal", 15, Text, FontWeight.SemiBold);
        tools = new WorkspaceToolHost(AppearanceUi.ThemeBackground, Text, Muted, Accent, AppearanceUi.ThemeSelected);
        statusBar = new StatusBarView(
            new(Surface, AppearanceUi.ThemeBorder, Text, Muted, Accent, AppearanceUi.ThemeWarning, AppearanceUi.ThemeAlert), Agents.BuildWaitingAgents());
        Context = PartsContext();
        parts = new(Context);
        Content = Toolbar.Layout();
        parts.Tools.Ports.Watch.Changed += Panels.RefreshDockWatch;
        surfaces = new(InputScopes, AlDialogHost.For(this), tools, search, palette, alcPanel, Toolbar.sidebar, Toolbar.inspectorDock,
            Panels.rightDock, AssistantUi.quickAsk!, () => AssistantUi.AskInputTarget);
        InputScopes.Changed += RefreshInputTarget;
        AlDialogHost.For(this).Changed += RefreshInputTarget;
        AlDialogHost.For(this).Changed += Landing.QueueHome;
        firstScreenPending = createDefault;
        AppearanceUi.InitTheme();
        Saving.ConfigureMainSnapshots();
        Agents.ConfigureAgentAccounts();
        TabBar.ConfigureAgentStates();

        controller.Changed += TabBar.HearBells;
        controller.Changed += Refresh;
        PaneRevival.Watch(controller, () => PaneUi.panes.Values);
        controller.Reported += ReportFromTerminal;
        if (!diagnostic)
            Opened += async (_, _) =>
            {
                await controller.StartAsync();
                if (!createDefault) return;
                if (!closing && controller.Connected && Toolbar.tabs.Views.Count == 0) await ScreenUi.NewScreenAsync(null, FirstScreenFolder);
                firstScreenPending = false;
                Landing.QueueHome();
            };
        // Windows gives little time to close when it shuts down.
        Closing += (_, e) =>
        {
            Phases.SystemShutsDown = e.CloseReason == WindowCloseReason.OSShutdown;
            // Alt+F4 and the taskbar.
            if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing) closesFrame = true;
        };
        Closing += lifecycle.OnClosing;
        Opened += (_, _) => _ = Programs.RefreshConnectionsAsync();
        Opened += (_, _) => _ = UiCommand.RunAsync(SavedSessionNames.ReadAsync, "Read saved session names");
        AddHandler(KeyDownEvent, InputUi.WorkspaceKeyDown, RoutingStrategies.Tunnel);
        if (!diagnostic) WindowState = WindowState.Maximized;
        Refresh();
    }
    internal SessionController Controller => controller;
    internal TerminalView Terminal => PaneUi.ActiveTerminal;

    internal void Refresh()
    {
        Toolbar.RefreshWorkspace();
        Explorer.UpdateScreenOverview();
        PaneUi.RefreshPaneNames();
        var input = PaneUi.ActiveController;
        heading.Text = input.Current is { } active ? $"Active  ·  {ShellName(active.Shell)}  ·  {active.ProcessId}" : "No active terminal";
        RefreshInputTarget();
        Monitoring.SyncResourceTarget();
    }

    internal void ReportFromTerminal(string text, NoticeSeverity severity, bool sessionLimit = false) =>
        Notify(text, severity, sessionLimit ? BackgroundAction : null);

    internal bool CanTakeControl => controller.Connected && !controller.Busy &&
        PaneUi.ActiveController.Current is { CanWrite: false, Exited: false };
    internal bool BlocksTerminalInput => !InputScopes.TerminalHasKeys;

    internal void RestoreWorkspaceFocus()
    {
        if (AssistantUi.QuickAskVisible) AssistantUi.assistant?.FocusQuestion();
        else WindowFocusController.Restore(tools, PaneUi.ActiveTerminal, PaneUi.ActiveController.Current is not null);
    }

    internal void RefreshInputTarget()
    {
        if (Content is AlDialogHost) statusBar.Activity.IsVisible = !InputScopes.Has(InputScope.Dialog);
        InputUi.RefreshAlcScope();
        Panels.ShowInputDestination(WindowFocusController.InputDestination(InputScopes.Top, PaneUi.ActiveController));
    }

    private async Task FinishClosingAsync()
    {
        Developer.devParts?.Dispose();
        using var activity = statusBar.Activity.Begin("Closing window…");
        IsEnabled = false;
        AlDialogHost.For(this).Cancel();
        await place.CloseAsync();
        await parts.DisposeAsync();
        AlDialogHost.For(this).Changed -= RefreshInputTarget;
        AlDialogHost.For(this).Changed -= Landing.QueueHome;
        controller.Changed -= Refresh;
        controller.Reported -= ReportFromTerminal;
        RemoveHandler(KeyDownEvent, InputUi.WorkspaceKeyDown);
        try
        {
            // Screens and panes stay until the layout is captured, which can wait for a change to end.
            activity.Message = "Saving layout…";
            await Saving.FlushPendingLayoutAsync();
            activity.Message = "Closing window…";
            search.Dismiss(false);
            ScreenUi.ClearScreens();
        }
        finally
        {
            try { await Task.WhenAll(PaneUi.layouts.Keys.ToArray().Select(PaneUi.DisposeTabPanesAsync)); }
            finally
            {
                await Task.WhenAll(controller.DisposeAsync().AsTask(), extensionHost.DisposeAsync().AsTask());
            }
        }
    }

    internal Task CloseForRestoreRollbackAsync()
    {
        Phases.TryEnter(WindowPhase.RestoringLayout, out _, out _);
        return lifecycle.CloseAsync();
    }
    private static string ShellName(string shell) => WorkspaceStyle.ProfileLabel(shell);

    internal static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    // Dialog actions get their colours from the dialog host. Ghost buttons are styled by the bar that holds them.
    internal static Button ActionButton(string text, WorkspaceButtonVariant variant = WorkspaceButtonVariant.Secondary) =>
        variant == WorkspaceButtonVariant.Ghost
            ? WorkspaceButtonStyle.Mark(new Button
            {
                Content = text, CornerRadius = new CornerRadius(0), Padding = new Thickness(10, 6),
                VerticalAlignment = VerticalAlignment.Center
            }, variant)
            : WorkspaceButtonStyle.CreateAction(text, variant);
    internal NoticeLog Notices { get; } = new(TimeProvider.System);

    public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
        Notices.Post(text, severity, action);

    // A terminal in background counts against the host limit, so the notice of a refused launch leads to those.
    private NoticeAction BackgroundAction => new("Show background terminals", ShowBackgroundTerminalsAsync);

    internal Task ShowBackgroundTerminalsAsync()
    {
        if (closing) return Task.CompletedTask;
        if (Toolbar.tabs.Views.Count > 0) tools.ReturnToTerminal();
        else tools.Open(WorkspaceToolHost.HomePage);
        if (!Toolbar.sidebar.IsVisible) InputUi.ToggleOverview();
        sessionOverview?.ShowAllTerminals();
        return Task.CompletedTask;
    }
    internal readonly WindowPlace place;

    /// <summary>The window that the person sees where this session lives.</summary>
    internal TerminalWindow ShownInFrame => (TerminalWindow)place.ShownWindow;
    public bool IsShownInFrame => place.IsShown;

    internal bool closesFrame
    {
        get => place.ClosesAll;
        set => place.ClosesAll = value;
    }
    internal IReadOnlyList<TerminalWindow> FrameMembers => [.. place.Sessions.Select(session => ((WindowEndpoints)session).Window)];

    private void ShowBeside(TerminalWindow? neighbour, bool ownPlace = false) => place.ShowBeside(neighbour?.place, ownPlace);

    internal void BringForward() => place.BringForward();
    internal void CloseReplacedInFrame() => place.CloseReplaced();
    internal void MoveToOwnFrame() => place.MoveToOwn();

    /// <summary>The close button of the window, Alt+F4 and the command: every session of the place closes.</summary>
    protected override void RequestClose()
    {
        place.ClosesAll = true;
        Close();
    }

    /// <summary>The windows whose panes count beside those of this one. Checks replace them.</summary>
    internal Func<IEnumerable<IAgentWindow>> OpenTerminalWindows { get; set; } = AgentWindows.Open;

    // Until a new window has its first screen, or knows that it gets none.
    internal bool firstScreenPending;

    /// <summary>
    /// A window that runs itself shows Home while it has no screen. One that a check or a probe fills does not,
    /// unless it asks for it.
    /// </summary>
    internal bool ShowsHomeWithoutScreen { get; set; }
    internal readonly Button overview = ActionButton("Explorer", WorkspaceButtonVariant.Ghost);
    internal readonly TerminalSearchPanel search = new();
    internal readonly CommandPalette palette = new();

    internal static TerminalWindow StartupWindow()
    {
        var window = new TerminalWindow { firstScreenPending = true };
        window.Opened += async (_, _) =>
        {
            await window.Landing.ResumeLastAsync();
            window.firstScreenPending = false;
            window.Landing.QueueHome();
        };
        return window;
    }
    internal static bool StartupEnabled => !File.Exists(WorkspaceStorage.StartupMarker());

    internal static void SetStartup(bool enabled)
    {
        var path = WorkspaceStorage.StartupMarker();
        if (enabled) File.Delete(path);
        else using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
    }
    internal readonly WorkspaceToolHost tools;
    internal readonly WindowParts parts;
    internal readonly ScreenNames screenNames = new();
    private string ScreenTitle(Guid screen, int index) => screenNames.Title(screen, index);

    /// <summary>The parts and what they are built from. Only the desktop checks look at a window this way.</summary>
    internal WindowParts Parts => parts;
    internal WindowContext Context { get; }
    internal IToolPicker Picker => field ??= new ToolPicker(Dialogs, Notices);
    internal WindowEndpoints Seen { get; }

    internal WindowNavigator Navigate => field ??= new(Seen, paneState, () => tools.ReturnToTerminal(),
        Explorer.ShowTerminalAsync, id => Saving.TrySelectScreen(id), PaneUi.ActivateWorkspacePane, PaneUi.FocusPane, Toolbar.OpenWorkspaceToolAsync,
        RestoreWorkspaceFocus, BringForward);

    internal LayoutChanges LayoutUpdates => field ??= new(Phases, TabBar.UpdateScreenTabLabels,
        () =>
        {
            foreach (var window in TabBar.OpenSessionWindows()) window.Explorer.UpdateScreenOverview();
        }, () => Saving.HasSavableLayout, snapshotWriter.MarkDirty);

    private WindowContext PartsContext() => new()
    {
        ScreenNames = screenNames,
        Dialogs = Dialogs, Picker = Picker, Notices = Notices, Activity = statusBar.Activity,
        Pages = tools, Sides = Toolbar.sides, Place = place, Panes = paneState, Active = Seen, Navigator = Navigate, Opener = ScreenUi.CreateScreenOpener(), Windows = Seen,
        NewWindows = Seen, Screens = Toolbar.tabs, Navigation = navigation, Identities = PaneUi.identities, Layout = LayoutUpdates, Redraw = Seen,
        Brushes = brushes, Theme = AppearanceUi.theming, Settings = settings, Defaults = Programs.launchDefaults,
        Commands = Seen, Phases = Phases, Input = InputScopes, Life = Seen,
        Workspace = Workspace, Host = controller, Services = Services
    };

    internal SessionOverviewView? sessionOverview;

    /// <summary>Desktop checks can simulate closing the last window.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }
    internal const string AgentHistoryPage = AgentHistoryPanel.Name;
    internal const string FilesPage = FileBrowser.Name;

    Guid? IAgentWindow.ViewedSession =>
        IsActive && IsVisible && WindowState != WindowState.Minimized && !closing && !tools.IsVisible &&
        !Dialogs.IsOpen ? PaneUi.ActiveController.Current?.Id : null;
    bool IAgentWindow.FlashesForAgents => settings.Current.FlashOnAgentAttention != false;
    bool IAgentWindow.Shows(Guid session) => !closing && Toolbar.tabs.Views.Any(tab => paneState.SessionsOf(tab).Contains(session));

    void IAgentWindow.FlashForAgent()
    {
        // A hidden session has no taskbar button. In the active window its tab already shows the agent.
        var shown = ShownInFrame;
        if (ReferenceEquals(shown, this) || !shown.IsActive) TaskbarFlash.Flash(shown);
    }
    internal readonly CommandsPanel alcPanel = new();
    internal readonly SettingsPresenter settings = new(DesktopPreferencesStore.Open);
    internal PerUserGitBash PerUserShell { get; set; } = PerUserGitBash.OfThisUser;
    internal readonly StatusBarView statusBar;
    internal readonly DevMode dev = DevMode.FromEnvironment();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Developer.devAttached) return;
        Developer.devAttached = true;
        var plainTitle = Title;
        dev.Changed += Sync;
        AddHandler(KeyDownEvent, Developer.DevKeyDown, RoutingStrategies.Tunnel);
        Closed += (_, _) =>
        {
            dev.Changed -= Sync;
            RemoveHandler(KeyDownEvent, Developer.DevKeyDown);
            Developer.devParts?.Dispose();
        };
        Sync();

        void Sync()
        {
            Title = DevTitle.Compose(plainTitle, dev.Enabled);
            if (!dev.Enabled) Developer.devParts?.Themes.Reset();
        }
    }
    bool ITerminalPasteOwner.AcceptsPaste => !closing && !AlDialogHost.For(this).IsOpen;

    Task<bool> ITerminalPasteOwner.ConfirmPasteAsync(TerminalTheme theme, PasteQuestion question) =>
        ConfirmationDialog.ShowAsync(this, theme, question.Title, question.Message, "Paste", ConfirmationKind.Neutral);
    internal readonly WindowPaneState paneState = new();
    internal readonly Border workspaceSurface = new();

    /// <summary>Connects split and restored panes to a substitute host during desktop checks.</summary>
    internal Action<SessionController>? PaneConnecting { get; set; }
    internal readonly WindowSnapshotWriter snapshotWriter;
    WindowSnapshotWriter IWindowSnapshotParticipant.SnapshotWriter => snapshotWriter;
    internal const int ScreenLimit = RestoredScreens.Limit;
    internal static string SshDestinationSummary(ConnectionProfile profile) => SshDestinationLabel.For(profile);
    internal static bool IsMainSnapshotFailure(Exception failure) => SnapshotCommands.IsFailure(failure);

    internal static Task<WorkspaceAttachPlan> GetResumePlansAsync(WorkspaceSnapshot snapshot,
        CancellationToken token = default) => WindowRestorePlanner.ResumeAsync(snapshot, token);

    internal static WindowRestoration CreateForRestore(WorkspaceContext workspace, AppServices? services) =>
        new TerminalWindow(diagnostic: true, workspace: workspace, services: services).Saving.Restoration;
    internal static TerminalWindow FromRestore(WindowRestoration restored) => ((WindowEndpoints)restored.Destination).Window;

    internal static async Task<TerminalWindow> OpenRestoredMainWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume = false)
    {
        var restored = CreateForRestore(workspace, null);
        await restored.OpenSingleAsync(saved, plans, resume);
        return FromRestore(restored);
    }
    internal sealed record PreparedWindow(TerminalWindow Window, Func<Task> Attach);

    internal static async Task<PreparedWindow> PrepareRestoredWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, WorkspaceContext workspace, bool resume,
        TerminalWindow? neighbour = null, bool ownPlace = false, AppServices? services = null)
    {
        var pending = await CreateForRestore(workspace, services)
            .PrepareAsync(saved, plans, resume, neighbour?.Seen, ownPlace);
        return new(FromRestore(pending.Window), pending.Attach);
    }

    private async Task<PreparedWindow> ShowRestoredMainWindowAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, bool resume, TerminalWindow? neighbour, bool ownPlace)
    {
        var pending = await Saving.Restoration.ShowAsync(saved, plans, resume, neighbour?.Seen, ownPlace);
        return new(this, pending.Attach);
    }

    internal static Task RestoreControlAsync(IReadOnlyList<TerminalWindow> windows, bool resume) =>
        WindowRestoration.RestoreControlAsync(windows.Select(window => window.Saving.Restoration).ToArray(), resume);
    internal readonly ScreenLayoutState screens = new();

    internal Border CaptionSpacer() => CreateCaptionDragRegion();
    internal StackPanel CaptionButtons(IBrush brush) => BuildCaptionButtons(brush);
    internal void SetWindowTheme(TerminalTheme theme, ThemeColors colors) => ApplyWorkspaceTheme(theme, colors);
    internal void CloseFromCommand() => RequestClose();

    private void ShowNewTabOptions(Control anchor) => Toolbar.ShowNewTabOptions(anchor);
    internal bool ClosingPanes => ClosingScreens.ClosingPanes;
    internal Task<bool> ClosePaneAsync(Guid screen, Guid pane) => ClosingScreens.ClosePaneAsync(screen, pane);
    internal Task<bool> CloseScreenAsync(Guid screen) => ClosingScreens.CloseScreenAsync(screen);
    internal Task<bool> MoveToBackgroundAsync(Guid screen, Guid? pane = null) => ClosingScreens.MoveToBackgroundAsync(screen, pane);
    private Task<bool> EndActiveTerminalAsync() => ClosingScreens.EndActiveTerminalAsync();
    private void ToggleAlHome() => Landing.ToggleAlHome();
    private HomeView BuildHomePage() => Landing.BuildHomePage();
    private void QueueHome() => Landing.QueueHome();
    private WorkspaceTabs tabs => Toolbar.tabs;
    private void RefreshScreenLaunchFeedback() => Toolbar.RefreshScreenLaunchFeedback();
    internal void RefreshInventory(IReadOnlyList<SessionInfo> entries, bool connected) => Toolbar.RefreshInventory(entries, connected);
    internal Task ResumeLastAsync() => Landing.ResumeLastAsync();
    private Task EndBackgroundTerminalsAsync() => Explorer.EndBackgroundTerminalsAsync();
    internal Task<CliLaunchInput?> ReviewCliAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null) => Programs.ReviewCliAsync(snapshot, recovery);
    internal IEnumerable<WorkspaceCommand> FailedSshCommands() => Programs.FailedSshCommands();
    private AssistantPanel? assistant => AssistantUi.assistant;
    internal bool ReducedVoiceEffects => AssistantUi.ReducedVoiceEffects;
    internal VoiceRecordingBorder AssistantRecordingBorder() => AssistantUi.AssistantRecordingBorder();
    internal void SetAskRecording(VoiceRecordingBorder? border) => AssistantUi.SetAskRecording(border);
    internal void DismissQuickAsk(bool restoreFocus = true) => AssistantUi.DismissQuickAsk(restoreFocus);
    internal Task OpenAssistantDockAsync() => AssistantUi.OpenAssistantDockAsync();
    internal Task ConfigureAssistantAsync() => AssistantUi.ConfigureAssistantAsync();
    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action) => AssistantUi.ReviewAssistantTextAsync(title, text, action);
    public bool ReducedActivityEffects => AppearanceUi.ReducedActivityEffects;
    internal Func<IVoiceSource> CreateVoiceSource
    {
        get => field ??= () => new VoiceProcess(Services.Voice.Runtime);
        init;
    }
    internal Task TranscribeAsync(bool startImmediately, bool fromShortcut = false) => AssistantUi.TranscribeAsync(startImmediately, fromShortcut);
    internal FileBrowser Browser => FileTools.Browser;
    private FilesView files => FileTools.files;
    internal bool ShowingFiles => FileTools.ShowingFiles;
    private Task<string> RenameSavedSessionAsync(Guid id, string name) => SessionsUi.RenameSavedSessionAsync(id, name);
    private Task<string> DeleteSavedSessionAsync(Guid id) => SessionsUi.DeleteSavedSessionAsync(id);
    internal Task<string> OpenCatalogEntryAsync(Guid id) => SessionsUi.OpenCatalogEntryAsync(id);
    private Task RefreshProjectsAsync() => SessionsUi.RefreshProjectsAsync();
    private Task RemoveSessionFromProjectAsync() => SessionsUi.RemoveSessionFromProjectAsync();
    internal Task ChangeProjectFolderAsync(Guid id, string? folder) => SessionsUi.ChangeProjectFolderAsync(id, folder);
    internal Task OpenSessionRecoveryAsync() => SessionsUi.OpenSessionRecoveryAsync();
    internal Task EditRecoverySettingsAsync() => SessionsUi.EditRecoverySettingsAsync();
    internal Task ReviewSavedToolAsync() => SessionsUi.ReviewSavedToolAsync();
    private Task<(Guid ProfileId, bool Save)?> ChooseRecoveryAccountAsync(string tool, IReadOnlyList<AgentProfile> profiles) => SessionsUi.ChooseRecoveryAccountAsync(tool, profiles);
    private Task<OpenConversationAction> AskAboutOpenConversationAsync(bool shown) => SessionsUi.AskAboutOpenConversationAsync(shown);
    private Task<string> StartSessionTerminalsAsync(Guid id) => SessionsUi.StartSessionTerminalsAsync(id);
    private void AddRecoveryActions(Guid tab, Guid id, Pane view, WorkspacePaneSnapshot binding, bool ended = false) => SessionsUi.AddRecoveryActions(tab, id, view, binding, ended);
    internal IAgentStartDialogs? StartDialogs { get => Agents.StartDialogs; set => Agents.StartDialogs = value; }
    internal Func<IAgentAdapter, CliCandidate?>? StartLookup { get => Agents.StartLookup; set => Agents.StartLookup = value; }
    internal bool StartingAgent => Agents.StartingAgent;
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null) => Agents.StartAgentAsync(launch, paneId);
    internal Task<SessionInfo?> SplitWithAgentAsync(Guid profileId, WorkspaceAxis axis) => Agents.SplitWithAgentAsync(profileId, axis);
    internal Task<bool> ApproveAgentProgramAsync(string adapterId) => Agents.ApproveAgentProgramAsync(adapterId);
    internal AgentAccountActions AccountActions => Agents.AccountActions;
    internal int? DefaultBudgetCpu => Monitoring.DefaultBudgetCpu;
    internal Task OpenBudgetsAsync() => Monitoring.OpenBudgetsAsync();
    internal BudgetTarget[] LiveBudgets() => Monitoring.LiveBudgets();
    private void ToggleFullScreen() => InputUi.ToggleFullScreen();
    internal Func<Key, bool, bool> TypesWithAltGr { get => InputUi.TypesWithAltGr; set => InputUi.TypesWithAltGr = value; }
    private void TogglePalette() => InputUi.TogglePalette();
    internal bool CanLaunch => InputUi.CanLaunch;
    private Task<CommandOutcome> RunWorkspaceActionAsync(string id, Guid? view) => InputUi.RunWorkspaceActionAsync(id, view);
    private void OpenAlc() => InputUi.OpenAlc();
    private void RestoreAlcFocus() => InputUi.RestoreAlcFocus();
    private void ShowCommandResult(CommandOutcome outcome) => InputUi.ShowCommandResult(outcome);
    private CommandRegistry Registry => CatalogUi.Registry;
    private IEnumerable<WorkspaceCommand> Commands() => CatalogUi.Commands();
    internal Task RunCommandAsync(string id, string? variant = null) => CatalogUi.RunCommandAsync(id, variant);
    private CommandContext CommandContextNow() => InputUi.CommandContextNow();
    private void RefreshInputPreferences(DesktopPreferences preferences) => Options.RefreshInputPreferences(preferences);
    private void RefreshSettingsChoices() => Options.RefreshSettingsChoices();
    private Task<bool> OpenSettingsAsync() => Options.OpenSettingsAsync();
    private Task OpenSettingsTargetAsync(SettingsTarget target) => Options.OpenSettingsTargetAsync(target);
    internal Task<SessionInfo?> NewScreenAsync(string? shell, string? folder) => ScreenUi.NewScreenAsync(shell, folder);
    private void ShowOpenedScreen(Guid screen, Pane pane) => ScreenUi.ShowOpenedScreen(screen, pane);
    private IEnumerable<WorkspaceCommand> DevCommands() => Developer.DevCommands();
    private void ToolsToggleEffects() => Developer.ToolsToggleEffects();
    internal Task<int> DevScreenshotThemesAsync(IReadOnlyList<TerminalTheme> themes, string folder,
        CancellationToken cancellation = default) => Developer.DevScreenshotThemesAsync(themes, folder, cancellation);
    internal Task ArchiveTerminalAsync() => AppearanceUi.ArchiveTerminalAsync();
    internal Task ViewArchiveAsync() => AppearanceUi.ViewArchiveAsync();
    internal Task DeleteArchiveAsync() => AppearanceUi.DeleteArchiveAsync();
    private void ApplyTheme(TerminalTheme theme) => AppearanceUi.ApplyTheme(theme);
    private void CommitTheme(TerminalTheme? own) => AppearanceUi.CommitTheme(own);
    private Task ChooseTheme() => AppearanceUi.ChooseTheme();
    private void RenderScreenTabs() => TabBar.RenderScreenTabs();
    private void CloseSession(Guid id) => TabBar.CloseSession(id);
    private Dictionary<Guid, WorkspaceLayout> layouts => PaneUi.layouts;
    private Dictionary<Guid, Pane> panes => PaneUi.panes;
    private Dictionary<Guid, string> paneNames => PaneUi.paneNames;
    private Dictionary<Guid, WorkspacePaneSnapshot> restoredPaneBindings => PaneUi.restoredPaneBindings;
    private Dictionary<Guid, ConnectionProfile> sshProfiles => PaneUi.sshProfiles;
    internal SessionController ActiveController => PaneUi.ActiveController;
    private TerminalView ActiveTerminal => PaneUi.ActiveTerminal;
    private Pane PreparePane(WorkspacePane leaf, Guid generation) => PaneUi.PreparePane(leaf, generation);
    private IPaneHandle? ActivePaneHandle() => PaneUi.ActivePaneHandle();
    private void ConfigurePaneMenu(WorkspacePane pane, Pane view) => PaneUi.ConfigurePaneMenu(pane, view);
    private void ActivateWorkspacePane(Guid id) => PaneUi.ActivateWorkspacePane(id);
    private void FocusPane(Guid id) => PaneUi.FocusPane(id);
    private Task SplitWorkspaceAsync(WorkspaceAxis axis) => PaneUi.SplitWorkspaceAsync(axis);
    private void RefreshActivePane() => PaneUi.RefreshActivePane();
    internal Task<(Guid? Id, string Message, NoticeSeverity Severity)> SaveMainSnapshotAsync(
        WorkspaceSnapshotKind kind, string? name) => Saving.SaveMainSnapshotAsync(kind, name);
    internal WorkspaceWindowSnapshot? CaptureMainWindow() => Saving.CaptureMainWindow();
    internal void CompleteWorkspaceResume() => Saving.CompleteWorkspaceResume();
    private Task<PendingRestoredScreen> CreateRestoredScreenAsync(WorkspaceTabSnapshot tab,
        IReadOnlyList<WorkspacePaneRestore> plans, bool preserveIds) => Saving.CreateRestoredScreenAsync(tab, plans, preserveIds);
    private void InstallRestoredScreen(PendingRestoredScreen screen) => Saving.InstallRestoredScreen(screen);
    private Task AttachRestoredScreenAsync(PendingRestoredScreen screen, bool allowPlaceholder = false,
        Action? resolved = null) => Saving.AttachRestoredScreenAsync(screen, allowPlaceholder, resolved);
    private void ShowPaneLayout(WorkspaceLayout layout) => ScreenUi.ShowPaneLayout(layout);
    internal Task SelectAsync(Guid? id) => ScreenUi.SelectAsync(id);
    private Task TakeAsync() => ScreenUi.TakeAsync();
    private Task SelectViewAsync(Guid? viewId) => ScreenUi.SelectViewAsync(viewId);
}
