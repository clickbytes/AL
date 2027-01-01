using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow : AlWindow, IWorkspaceWindow
{
    private readonly ThemeBrushes brushes = new();
    private SolidColorBrush Surface => brushes.Surface;
    private SolidColorBrush Text => brushes.Text;
    private SolidColorBrush Muted => brushes.Muted;
    private SolidColorBrush Accent => brushes.Accent;
    internal IDialogs Dialogs { get; }
    // The link to the session host. It attaches to no terminal: each pane has a connection of its own for that.
    private readonly SessionController controller = new();
    private readonly ExtensionHostService extensionHost = new();
    private readonly TextBlock heading;
    private readonly WindowLifecycle lifecycle;
    private readonly WindowNavigationState navigation = new();
    internal InputScopes InputScopes { get; }
    private InputSurfaces surfaces = null!;
    private readonly bool isDiagnostic;
    private bool closing => Phases.IsClosing;
    internal WindowPhases Phases { get; } = new();

    /// <summary>What this window shares with the other windows of the process.</summary>
    internal AppServices Services { get; }

    public WorkspaceContext Workspace { get; }
    private string? FirstScreenFolder { get; init; }
    bool IWorkspaceWindow.IsChangingLayout => Phases.IsChangingLayout;
    bool IWorkspaceWindow.IsClosing => closing;
    bool IWorkspaceWindow.CanBeReplaced => !closing && !controller.Busy && !Phases.IsChangingLayout &&
        tabs.Views.Count == 0;
    void IWorkspaceWindow.CloseReplaced() => Close();
    // An empty window, for example one that shows saved layouts, is not stored.
    bool IWorkspaceWindow.HoldsLayout => HasSavableLayout || Phases.IsReceivingScreens;
    // Without the host the profile of a pane is unknown, unless its terminal or a saved layout has said it.
    bool IWorkspaceWindow.CanCapture => controller.Connected || panes.All(pane =>
        pane.Value.Controller.Current is not null || restoredPaneBindings.ContainsKey(pane.Key));
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => CaptureForSave();

    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false,
        AppServices? services = null)
    {
        Services = services ?? AppServices.Current;
        lifecycle = new WindowLifecycle(Phases, FinishClosingAsync, () => Close(),
            () => settingsView?.SubmitPendingText(), ConfirmRunningTerminalsAsync);
        Dialogs = new WindowDialogs(this, () => shownTheme);
        InputScopes = new(() => closing || controller.Busy);
        Workspace = workspace;
        Seen = new(this);
        place = new WindowPlace(this, Seen, Phases, lifecycle.CloseAsync, () => !firstScreenPending &&
            budgetWindow is null && ((IWorkspaceWindow)this).CanBeReplaced, Seen);
        snapshotWriter = new WindowSnapshotWriter(this, QueueFolderWrite);
        isDiagnostic = diagnostic;
        ShowsHomeWithoutScreen = !diagnostic;
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        Background = Brush.Parse("#13171D");
        heading = Label("Terminal", 15, Text, FontWeight.SemiBold);
        tools = new WorkspaceToolHost(ThemeBackground, Text, Muted, Accent, ThemeSelected);
        statusBar = new StatusBarView(
            new(Surface, ThemeBorder, Text, Muted, Accent, ThemeWarning, ThemeAlert), BuildWaitingAgents());
        Context = PartsContext();
        parts = new(Context);
        Content = Layout();
        parts.Tools.Ports.Watch.Changed += RefreshDockWatch;
        surfaces = new(InputScopes, AlDialogHost.For(this), tools, search, palette, alcPanel, sidebar, inspectorDock,
            rightDock, quickAsk!, () => AskInputTarget);
        InputScopes.Changed += RefreshInputTarget;
        AlDialogHost.For(this).Changed += RefreshInputTarget;
        AlDialogHost.For(this).Changed += QueueHome;
        firstScreenPending = createDefault;
        InitTheme();
        ConfigureMainSnapshots();
        ConfigureAgentAccounts();
        ConfigureAgentStates();

        controller.Changed += HearBells;
        controller.Changed += Refresh;
        PaneRevival.Watch(controller, () => panes.Values);
        controller.Reported += ReportFromTerminal;
        if (!diagnostic)
            Opened += async (_, _) =>
            {
                await controller.StartAsync();
                if (!createDefault) return;
                if (!closing && controller.Connected && tabs.Views.Count == 0) await NewScreenAsync(null, FirstScreenFolder);
                firstScreenPending = false;
                QueueHome();
            };
        // Windows gives little time to close when it shuts down.
        Closing += (_, e) =>
        {
            Phases.SystemShutsDown = e.CloseReason == WindowCloseReason.OSShutdown;
            // Alt+F4 and the taskbar.
            if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing) closesFrame = true;
        };
        Closing += lifecycle.OnClosing;
        Opened += (_, _) => _ = RefreshConnectionsAsync();
        Opened += (_, _) => _ = UiCommand.RunAsync(SavedSessionNames.ReadAsync, "Read saved session names");
        AddHandler(KeyDownEvent, WorkspaceKeyDown, RoutingStrategies.Tunnel);
        if (!diagnostic) WindowState = WindowState.Maximized;
        Refresh();
    }

    internal SessionController Controller => controller;
    internal TerminalView Terminal => ActiveTerminal;

    private void Refresh()
    {
        RefreshWorkspace();
        UpdateScreenOverview();
        RefreshPaneNames();
        var input = ActiveController;
        heading.Text = input.Current is { } active ? $"Active  ·  {ShellName(active.Shell)}  ·  {active.ProcessId}" : "No active terminal";
        RefreshInputTarget();
        SyncResourceTarget();
    }

    private void ReportFromTerminal(string text, NoticeSeverity severity, bool sessionLimit = false) =>
        Notify(text, severity, sessionLimit ? BackgroundAction : null);

    private bool CanTakeControl => controller.Connected && !controller.Busy &&
        ActiveController.Current is { CanWrite: false, Exited: false };

    internal bool BlocksTerminalInput => !InputScopes.TerminalHasKeys;

    private void RestoreWorkspaceFocus()
    {
        if (QuickAskVisible) assistant?.FocusQuestion();
        else WindowFocusController.Restore(tools, ActiveTerminal, ActiveController.Current is not null);
    }

    private void RefreshInputTarget()
    {
        if (Content is AlDialogHost) statusBar.Activity.IsVisible = !InputScopes.Has(InputScope.Dialog);
        RefreshAlcScope();
        ShowInputDestination(WindowFocusController.InputDestination(InputScopes.Top, ActiveController));
    }


    private async Task FinishClosingAsync()
    {
        devParts?.Dispose();
        using var activity = statusBar.Activity.Begin("Closing window…");
        IsEnabled = false;
        AlDialogHost.For(this).Cancel();
        await place.CloseAsync();
        await parts.DisposeAsync();
        AlDialogHost.For(this).Changed -= RefreshInputTarget;
        AlDialogHost.For(this).Changed -= QueueHome;
        controller.Changed -= Refresh;
        controller.Reported -= ReportFromTerminal;
        RemoveHandler(KeyDownEvent, WorkspaceKeyDown);
        try
        {
            // Screens and panes stay until the layout is captured, which can wait for a change to end.
            activity.Message = "Saving layout…";
            await FlushPendingLayoutAsync();
            activity.Message = "Closing window…";
            search.Dismiss(false);
            ClearScreens();
        }
        finally
        {
            try { await Task.WhenAll(layouts.Keys.ToArray().Select(DisposeTabPanesAsync)); }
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

    private static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    // Dialog actions get their colours from the dialog host. Ghost buttons are styled by the bar that holds them.
    private static Button ActionButton(string text, WorkspaceButtonVariant variant = WorkspaceButtonVariant.Secondary) =>
        variant == WorkspaceButtonVariant.Ghost
            ? WorkspaceButtonStyle.Mark(new Button
            {
                Content = text, CornerRadius = new CornerRadius(0), Padding = new Thickness(10, 6),
                VerticalAlignment = VerticalAlignment.Center
            }, variant)
            : WorkspaceButtonStyle.CreateAction(text, variant);
}
