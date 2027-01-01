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

    private WindowNavigator Navigate => field ??= new(Seen, paneState, () => tools.ReturnToTerminal(),
        ShowTerminalAsync, id => TrySelectScreen(id), ActivateWorkspacePane, FocusPane, OpenWorkspaceToolAsync,
        RestoreWorkspaceFocus, BringForward);

    private LayoutChanges LayoutUpdates => field ??= new(Phases, UpdateScreenTabLabels,
        () =>
        {
            foreach (var window in OpenSessionWindows()) window.UpdateScreenOverview();
        }, () => HasSavableLayout, snapshotWriter.MarkDirty);

    private WindowContext PartsContext() => new()
    {
        ScreenNames = screenNames,
        Dialogs = Dialogs, Picker = Picker, Notices = Notices, Activity = statusBar.Activity,
        Pages = tools, Sides = sides, Place = place, Panes = paneState, Active = Seen, Navigator = Navigate, Opener = CreateScreenOpener(), Windows = Seen,
        NewWindows = Seen, Screens = tabs, Navigation = navigation, Identities = identities, Layout = LayoutUpdates, Redraw = Seen,
        Brushes = brushes, Theme = theming, Settings = settings, Defaults = launchDefaults,
        Commands = Seen, Phases = Phases, Input = InputScopes, Life = Seen,
        Workspace = Workspace, Host = controller, Services = Services
    };

    private sealed class Self(TerminalWindow window) : IActivePane,
        ICommandRunner, IWindowLife, IAskVoiceHost, INewWindow, IOpenWindows, IWindowFactory,
        IRedraw
    {
        internal TerminalWindow Window => window;

        SessionController IActivePane.Controller => window.ActiveController;
        TerminalView IActivePane.Terminal => window.ActiveTerminal;
        Func<bool> IActivePane.Capture() => window.CaptureLocationTarget();

        void IRedraw.Window() => window.Refresh();
        void IRedraw.Layout()
        {
            window.navigation.Invalidate();
            window.Refresh();
        }
        void IRedraw.Sessions() => window.RefreshSessionTabs();
        void IRedraw.ScreenTabs() => window.UpdateScreenTabLabels();
        void IRedraw.Overview() => window.UpdateScreenOverview();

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
        INavigator IOpenWindow.Navigator => window.Navigate;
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
