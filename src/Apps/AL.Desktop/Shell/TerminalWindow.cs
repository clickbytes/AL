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
    private readonly TextBlock status;
    private readonly TextBlock heading;
    private readonly TextBlock role;
    private readonly Button connect = ActionButton("Connect", WorkspaceButtonVariant.Ghost);
    private readonly Button take = ActionButton("Take control", WorkspaceButtonVariant.Ghost);
    private readonly WindowLifecycle lifecycle;
    private readonly WindowNavigationState navigation = new();
    private readonly TerminalResizeController resize;
    private Guid? selected => navigation.Selected;
    private TerminalFrame? shown;
    private readonly bool isDiagnostic;
    private bool closing => lifecycle.IsClosing;
    private bool systemShutdown;

    public WorkspaceContext Workspace { get; }
    bool IWorkspaceWindow.IsChangingLayout => restoringMainSnapshot || importingScreen || splitting;
    bool IWorkspaceWindow.IsClosing => closing;
    bool IWorkspaceWindow.CanBeReplaced => !closing && !controller.Busy && !splitting && !((IWorkspaceWindow)this).HoldsLayout;
    void IWorkspaceWindow.CloseReplaced() => Close();
    // An empty window, for example one that shows saved layouts, is not stored.
    bool IWorkspaceWindow.HoldsLayout => tabs.Views.Count > 0 || restoringMainSnapshot || importingScreen;
    // Without the host the profiles of live tabs are unknown.
    bool IWorkspaceWindow.CanCapture => controller.Connected || tabs.Views.All(tab => tab.IsRestored);
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => CaptureForSave();

    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false)
    {
        lifecycle = new WindowLifecycle(FinishClosingAsync, () => Close(),
            () => ConfirmSettingsNavigationAsync(tools.Current ?? string.Empty));
        resize = new TerminalResizeController(controller, terminal, () => controller.ActiveWriter, 120);
        Workspace = workspace;
        snapshotWriter = new WindowSnapshotWriter(this, QueueFolderWrite);
        isDiagnostic = diagnostic;
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        Background = Brush.Parse("#13171D");
        status = Label("", 12, Muted);
        status.Name = "WorkspaceStatusMessage";
        heading = Label("Terminal", 15, Text, FontWeight.SemiBold);
        role = Label("", 12, Accent);
        role.Name = "WorkspaceSessionState";
        Content = Layout();
        AlDialogHost.For(this).Changed += RefreshInputTarget;
        InitTheme();
        ConfigureMainSnapshots();
        ConfigureAgentAccounts();
        ConfigureAgentStates();
        ToolTip.SetTip(take, "Take input control from the current client.");

        controller.Changed += Refresh;
        controller.TerminalEnded += id =>
        {
            if (tabs.FindSession(id) is { } tab)
                ScheduleExitedPane(tab.ViewId, tab.ViewId, displayedTab == tab.ViewId);
        };
        controller.OutputChanged += RefreshOutput;
        if (!diagnostic)
            Opened += async (_, _) =>
            {
                await controller.StartAsync();
                if (createDefault && !closing && controller.Connected && tabs.Views.Count == 0) await NewTabAsync();
            };
        // Windows gives little time to close when it shuts down.
        Closing += (_, e) => systemShutdown = e.CloseReason == WindowCloseReason.OSShutdown;
        Closing += lifecycle.OnClosing;
        Opened += (_, _) => _ = RefreshConnectionsAsync();
        connect.Click += async (_, _) => await controller.StartAsync();
        AddHandler(KeyDownEvent, WorkspaceKeyDown, RoutingStrategies.Tunnel);
        if (!diagnostic) WindowState = WindowState.Maximized;
        take.Click += async (_, _) => await TakeAsync();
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
        var ready = controller.Connected && !controller.Busy;
        connect.IsVisible = !controller.Connected;
        connect.IsEnabled = !controller.Busy;
        RefreshWorkspace(current);
        UpdateScreenOverview();
        if (tools.Current == WorkspaceToolHost.HomePage) RefreshAlHomeSummary();
        RefreshPrimaryPaneHeader();
        var input = ActiveController;
        var writing = input.CanWrite;
        take.IsVisible = input.Current is { CanWrite: false, Exited: false };
        take.IsEnabled = ready && input.Current is { CanWrite: false, Exited: false };
        heading.Text = input.Current is { } active ? $"Active  ·  {ShellName(active.Shell)}  ·  {active.ProcessId}" : "No active terminal";
        role.Text = input.Current switch
        {
            { Exited: true } => "Exited",
            { CanWrite: true } => writing ? "In control" : "Synchronizing…",
            not null => "Observer",
            _ => "No terminal attached"
        };
        status.Text = input.Message is "Input control granted" or "Watching session" ? "" : input.Message;
        role.Foreground = input.Current is { Exited: true } ? ThemeAlert : writing && ready ? Accent : Muted;
        RefreshInputTarget();
        SyncResourceTarget();
        resize.WriterChanged();
        terminal.CanWrite = controller.CanWrite && !controller.Busy;
        RefreshOutput();
        RefreshTerminalStyle(current?.Id);
        WatchLostSsh();
    }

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

    internal bool BlocksTerminalInput => closing || AlDialogHost.For(this).IsOpen || controller.Busy || tools.IsVisible || search.IsVisible || palette.IsVisible || alcPanel.IsVisible;

    private void RestoreWorkspaceFocus() =>
        WindowFocusController.Restore(tools, ActiveTerminal, ActiveController.Current is not null, start, resume);

    private void RefreshInputTarget()
    {
        RefreshAlcScope();
        ShowInputDestination(WindowFocusController.InputTarget(search.IsVisible, alcPanel.IsVisible,
            palette.IsVisible, tools.Current, ActiveController));
    }

    private Task PasteAsync()
    {
        if (BlocksTerminalInput || ActivePane is not null || controller.ActiveWriter is not { } target)
            return Task.CompletedTask;
        var capture = CaptureCommandTarget(ActiveViewId);
        return TerminalPaste.RunAsync(terminal, controller, target,
            () => !BlocksTerminalInput && ActivePane is null && CommandBlocker(capture) is null);
    }

    private Task DropAsync(IReadOnlyList<string> paths)
    {
        if (BlocksTerminalInput || ActivePane is not null) return Task.CompletedTask;
        var capture = CaptureCommandTarget(ActiveViewId);
        return TerminalDrop.RunAsync(terminal, controller, controller.ActiveWriter,
            () => !BlocksTerminalInput && ActivePane is null && CommandBlocker(capture) is null, paths);
    }

    private Task<bool> ConfirmAsync(string title, string message, string action, ConfirmationKind kind,
        WorkspaceIcon? icon = null) =>
        ConfirmationDialog.ShowAsync(this, DialogTheme, title, message, action, kind, icon);

    private void QueueResize() => resize.Queue();

    private async Task FinishClosingAsync()
    {
        IsEnabled = false;
        AlDialogHost.For(this).Cancel();
        AlDialogHost.For(this).Changed -= RefreshInputTarget;
        samples.Clear();
        resize.Dispose();
        controller.Changed -= Refresh;
        controller.OutputChanged -= RefreshOutput;
        RemoveHandler(KeyDownEvent, WorkspaceKeyDown);
        try
        {
            // Screens and panes stay until the layout is captured, which can wait for a change to end.
            await FlushPendingLayoutAsync();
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
