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
    private readonly SolidColorBrush Surface = new(Color.Parse("#20252E"));
    private readonly SolidColorBrush Text = new(Color.Parse("#E1E9F1"));
    private readonly SolidColorBrush Muted = new(Color.Parse("#AEBECD"));
    private readonly SolidColorBrush Accent = new(Color.Parse("#91DEC5"));
    private readonly TerminalView terminal = new();
    private readonly SessionController controller = new();
    private readonly ExtensionHostService extensionHost = new();
    private readonly TextBlock heading;
    private readonly Button take = new() { Content = "Take control" };
    private readonly WindowLifecycle lifecycle;
    private readonly WindowNavigationState navigation = new();
    private readonly TerminalResizeController resize;
    private Guid? selected => navigation.Selected;
    private TerminalFrame? shown;
    private readonly bool isDiagnostic;
    private bool closing => lifecycle.IsClosing;
    private bool systemShutdown;

    public WorkspaceContext Workspace { get; }
    private string? FirstScreenFolder { get; init; }
    bool IWorkspaceWindow.IsChangingLayout => restoringMainSnapshot || importingScreen || splitting;
    bool IWorkspaceWindow.IsClosing => closing;
    bool IWorkspaceWindow.CanBeReplaced => !closing && !controller.Busy && !splitting && tabs.Views.Count == 0 &&
        !restoringMainSnapshot && !importingScreen;
    void IWorkspaceWindow.CloseReplaced() => Close();
    // An empty window, for example one that shows saved layouts, is not stored.
    bool IWorkspaceWindow.HoldsLayout => HasSavableLayout || restoringMainSnapshot || importingScreen;
    // Without the host the profiles of live tabs are unknown.
    bool IWorkspaceWindow.CanCapture => controller.Connected || tabs.Views.All(tab => tab.IsRestored);
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => CaptureForSave();

    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false)
    {
        lifecycle = new WindowLifecycle(FinishClosingAsync, () => Close(), () => settingsView?.SubmitPendingText(),
            ConfirmRunningTerminalsAsync);
        resize = new TerminalResizeController(controller, terminal, () => controller.ActiveWriter, 120);
        Workspace = workspace;
        frame = new(this);
        snapshotWriter = new WindowSnapshotWriter(this, QueueFolderWrite);
        isDiagnostic = diagnostic;
        ShowsHomeWithoutScreen = !diagnostic;
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        Background = Brush.Parse("#13171D");
        primaryPaneHeader = new PaneHeader(take) { IsVisible = false };
        heading = Label("Terminal", 15, Text, FontWeight.SemiBold);
        Content = Layout();
        AlDialogHost.For(this).Changed += RefreshInputTarget;
        AlDialogHost.For(this).Changed += QueueHome;
        firstScreenPending = createDefault;
        InitTheme();
        ConfigureMainSnapshots();
        ConfigureAgentAccounts();
        ConfigureAgentStates();
        ToolTip.SetTip(take, "Take input control from the current client.");

        controller.Changed += HearBells;
        controller.Changed += Refresh;
        controller.Reported += ReportFromTerminal;
        controller.TerminalEnded += ended =>
        {
            if (tabs.FindSession(ended.Session.Id) is { } tab)
                ShowPaneEnd(tab.ViewId, tab.ViewId, ended.Session, ended.Generation, ended.End, ended.Last);
        };
        controller.OutputChanged += RefreshOutput;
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
            systemShutdown = e.CloseReason == WindowCloseReason.OSShutdown;
            // Alt+F4 and the taskbar.
            if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing) closesFrame = true;
        };
        Closing += lifecycle.OnClosing;
        Opened += (_, _) => _ = RefreshConnectionsAsync();
        Opened += (_, _) => _ = UiCommand.RunAsync(SavedSessionNames.ReadAsync, "Read saved session names");
        AddHandler(KeyDownEvent, WorkspaceKeyDown, RoutingStrategies.Tunnel);
        if (!diagnostic) WindowState = WindowState.Maximized;
        take.Click += async (_, _) =>
        {
            if (PrimaryViewId is Guid id) ActivateWorkspacePane(id);
            await TakeAsync();
            terminal.Focus();
        };
        terminal.GotFocus += (_, _) => { if (PrimaryViewId is Guid id) ActivateWorkspacePane(id); };
        terminal.Input += async text =>
        {
            if (!BlocksTerminalInput && ActivePane is null && !controller.Busy && controller.ActiveWriter is { } target)
                await controller.WriteAsync(text, target);
        };
        terminal.ButtonsReleased += text => ActivePane is null && controller.ActiveWriter is { } target
            ? controller.WriteAsync(text, target) : Task.CompletedTask;
        terminal.Paste += PasteAsync;
        terminal.FilesDropped += DropAsync;
        terminal.SizeChanged += (_, _) => QueueResize();
        Refresh();
    }

    internal SessionController Controller => controller;
    internal TerminalView Terminal => terminal;

    private void Refresh()
    {
        var current = controller.Current;
        RefreshWorkspace(current);
        UpdateScreenOverview();
        RefreshPrimaryPaneHeader();
        var input = ActiveController;
        heading.Text = input.Current is { } active ? $"Active  ·  {ShellName(active.Shell)}  ·  {active.ProcessId}" : "No active terminal";
        RefreshInputTarget();
        SyncResourceTarget();
        resize.WriterChanged();
        terminal.CanWrite = controller.CanWrite && !controller.Busy;
        RefreshOutput();
        RefreshTerminalStyle(current?.Id);
    }

    private void ReportFromTerminal(string text, NoticeSeverity severity, bool sessionLimit = false) =>
        Notify(text, severity, sessionLimit ? BackgroundAction : null);

    private bool CanTakeControl => controller.Connected && !controller.Busy &&
        ActiveController.Current is { CanWrite: false, Exited: false };

    private void RefreshOutput()
    {
        if (!ReferenceEquals(shown, controller.Frame))
        {
            shown = controller.Frame;
            terminal.ShowLive(controller);
            primaryFooter.OutputArrived(controller);
        }
        if (previewPane?.IsVisible == true && !ReferenceEquals(previewFrame, shown))
        {
            previewFrame = shown;
            previewTerminal.Show(shown);
        }
    }

    internal bool BlocksTerminalInput => closing || AlDialogHost.For(this).IsOpen || controller.Busy || tools.IsVisible ||
        search.IsVisible || palette.IsVisible || alcPanel.IsVisible || QuickAskVisible;

    private void RestoreWorkspaceFocus()
    {
        if (QuickAskVisible) assistant?.FocusQuestion();
        else WindowFocusController.Restore(tools, ActiveTerminal, ActiveController.Current is not null);
    }

    private void RefreshInputTarget()
    {
        if (Content is AlDialogHost dialogs) statusBar.Activity.IsVisible = !dialogs.IsOpen;
        RefreshAlcScope();
        var tool = QuickAskVisible ? AskInputTarget :
            sidebar.IsKeyboardFocusWithin ? "Keys go to Explorer" :
            inspectorDock.IsKeyboardFocusWithin ? $"Right dock · {WorkspaceToolDock.Label(rightDock.Current)} · Esc to terminal" :
            tools.Current ?? PaneHeader.PendingRole(ActiveController);
        ShowInputDestination(WindowFocusController.InputDestination(search.IsVisible, alcPanel.IsVisible,
            palette.IsVisible, tool, ActiveController));
    }

    private Task PasteAsync()
    {
        if (BlocksTerminalInput || ActivePane is not null || controller.ActiveWriter is not { } target)
            return Task.CompletedTask;
        var capture = CaptureCommandTarget(ActiveViewId);
        return TerminalPaste.RunAsync(terminal, controller, target,
            () => !BlocksTerminalInput && ActivePane is null && CommandBlocker(capture) is null,
            message => Notify(message, NoticeSeverity.Failure));
    }

    /// <summary>Why a drop of files cannot be typed now, when it cannot.</summary>
    internal string? DropBlocker => search.IsVisible ? TerminalDrop.FindOpen
        : alcPanel.IsVisible ? TerminalDrop.CommandsOpen
        : palette.IsVisible ? TerminalDrop.PaletteOpen : BlocksTerminalInput ? TerminalDrop.Busy : null;

    private Task DropAsync(IReadOnlyList<string> paths) => TerminalDrop.RunAsync(terminal, controller, DropBlocker, paths,
        () =>
        {
            if (ActivePane is not null || controller.ActiveWriter is not { } target) return null;
            var capture = CaptureCommandTarget(ActiveViewId);
            return (target, () => !BlocksTerminalInput && ActivePane is null && CommandBlocker(capture) is null);
        }, message => Notify(message, NoticeSeverity.Failure));

    private Task<bool> ConfirmAsync(string title, string message, string action, ConfirmationKind kind,
        WorkspaceIcon? icon = null) =>
        ConfirmationDialog.ShowAsync(this, DialogTheme, title, message, action, kind, icon);

    private void QueueResize() => resize.Queue();

    private async Task FinishClosingAsync()
    {
        using var activity = statusBar.Activity.Begin("Closing window…");
        IsEnabled = false;
        AlDialogHost.For(this).Cancel();
        await CloseFrameAsync();
        AlDialogHost.For(this).Changed -= RefreshInputTarget;
        AlDialogHost.For(this).Changed -= QueueHome;
        samples.Clear();
        resize.Dispose();
        controller.Changed -= Refresh;
        controller.Reported -= ReportFromTerminal;
        controller.OutputChanged -= RefreshOutput;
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
        restoringMainSnapshot = true;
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
