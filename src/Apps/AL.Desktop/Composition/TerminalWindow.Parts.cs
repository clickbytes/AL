using AL.Session.Contracts;

namespace AL.Desktop;

// The window as its parts see it. Each member moves to the part that does the work, until none is left here.
internal sealed partial class TerminalWindow
{
    private readonly WindowParts parts;
    private readonly ScreenNames screenNames = new();
    private string ScreenTitle(Guid screen, int index) => screenNames.Title(screen, index);

    /// <summary>The parts and what they are built from. Only the desktop checks look at a window this way.</summary>
    internal WindowParts Parts => parts;
    internal WindowContext Context { get; }

    private IToolPicker Picker => field ??= new ToolPicker(Dialogs, Notices);
    private Self Seen { get; }

    private WindowContext PartsContext() => new()
    {
        ScreenNames = screenNames,
        Dialogs = Dialogs, Picker = Picker, Notices = Notices, Activity = statusBar.Activity,
        Pages = tools, Sides = sides, Place = place, Panes = paneState, Active = Seen, Navigator = Seen, Opener = Seen, Windows = Seen,
        NewWindows = Seen, Screens = tabs, Navigation = navigation, Identities = identities, Layout = Seen, Redraw = Seen,
        Brushes = brushes, Theme = theming, Settings = settings, Defaults = launchDefaults,
        Commands = Seen, Phases = Phases, Input = InputScopes, Life = Seen,
        Workspace = Workspace, Host = controller, Services = Services
    };

    private sealed class Self(TerminalWindow window) : IActivePane, INavigator, IScreenOpener, ILayoutSaver,
        ICommandRunner, IWindowLife, IAskVoiceHost, INewWindow, IOpenWindows, IWindowFactory,
        IRedraw
    {
        internal TerminalWindow Window => window;

        SessionController IActivePane.Controller => window.ActiveController;
        TerminalView IActivePane.Terminal => window.ActiveTerminal;
        Func<bool> IActivePane.Capture() => window.CaptureLocationTarget();

        Task INavigator.ShowTerminalAsync(Guid sessionId) => window.JumpToTerminalAsync(sessionId);
        Task INavigator.ShowScreenAsync(Guid? screen) => window.SelectViewAsync(screen);
        void INavigator.ActivatePane(Guid pane) => window.ActivateWorkspacePane(pane);
        void INavigator.FocusPane(Guid pane) => window.FocusPane(pane);
        Task INavigator.OpenPageAsync(string page) => window.OpenWorkspaceToolAsync(page);
        void INavigator.LeavePage() => window.tools.ReturnToTerminal();
        void INavigator.RestoreFocus() => window.RestoreWorkspaceFocus();
        void INavigator.BringForward() => window.BringForward();

        string? IScreenOpener.Blocker => window.LaunchBlocker;
        (int Columns, int Rows) IScreenOpener.StartingGrid => window.StartingGrid;
        Task<SessionInfo?> IScreenOpener.OpenShellAsync(string? shell, string? folder) =>
            window.NewScreenAsync(shell, folder);
        Task<SessionInfo?> IScreenOpener.OpenAsync(PaneStart start, Action<Pane>? installed,
            Action<string>? notStarted) => window.OpenScreenAsync(start, installed, notStarted);

        void IRedraw.Window() => window.Refresh();
        void IRedraw.Layout()
        {
            window.navigation.Invalidate();
            window.Refresh();
        }
        void IRedraw.Sessions() => window.RefreshSessionTabs();
        void IRedraw.ScreenTabs() => window.UpdateScreenTabLabels();
        void IRedraw.Overview() => window.UpdateScreenOverview();

        void ILayoutSaver.Changed() => window.MarkMainSnapshotDirty();

        bool ICommandRunner.Available => window.CommandsAvailable;
        Task ICommandRunner.RunAsync(string id, string? variant) => window.RunCommandAsync(id, variant);

        bool IWindowLife.Ending => window.closing;

        bool IAskVoiceHost.IsActive => window.IsActive;
        bool IAskVoiceHost.DialogOpen => window.Dialogs.IsOpen;
        event EventHandler? IAskVoiceHost.Deactivated
        {
            add => window.Deactivated += value;
            remove => window.Deactivated -= value;
        }
        bool IAskVoiceHost.ReducedVoiceEffects => window.ReducedVoiceEffects;
        void IAskVoiceHost.PrepareVoice()
        {
            if (!window.isDiagnostic) window.Services.Voice.Runtime.Prepare();
        }
        IVoiceSource IAskVoiceHost.CreateVoiceSource() => window.CreateVoiceSource();
        VoiceRecordingBorder IAskVoiceHost.AssistantRecordingBorder() => window.AssistantRecordingBorder();
        void IAskVoiceHost.SetAskRecording(VoiceRecordingBorder? border) => window.SetAskRecording(border);

        WorkspaceContext IOpenWindow.Workspace => window.Workspace;
        WorkspaceTabs IOpenWindow.Screens => window.tabs;
        IPanes IOpenWindow.Panes => window.paneState;
        WindowPhases IOpenWindow.Phases => window.Phases;
        SessionController IOpenWindow.Host => window.controller;
        INavigator IOpenWindow.Navigator => this;
        IWindowPlace IOpenWindow.Place => window.place;
        WindowParts IOpenWindow.Parts => window.parts;
        void IOpenWindow.Close() => window.Close();

        void INewWindow.Show() => window.Show();
        void INewWindow.ShowBeside(IOpenWindow? neighbour, bool keepsPosition) =>
            window.place.ShowBeside((WindowPlace?)neighbour?.Place, keepsPosition);
        Task INewWindow.DiscardAsync() => window.CloseForRestoreRollbackAsync();

        INewWindow IWindowFactory.Create(WindowRequest request) => new TerminalWindow(
            diagnostic: !request.OpensFirstScreen, request.Workspace, request.OpensFirstScreen, window.Services)
        {
            FirstScreenFolder = request.Folder, PaneConnecting = window.PaneConnecting
        }.Seen;

        IOpenWindow IOpenWindows.Own => this;
        IReadOnlyList<IOpenWindow> IOpenWindows.All => [.. window.OpenSessionWindows().Select(open => open.Seen)];
    }
}
