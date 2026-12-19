using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow : Window, IWorkspaceWindow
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
    private readonly Button connect = ActionButton("Connect");
    private readonly Button take = ActionButton("Take control");
    private readonly WindowLifecycle lifecycle;
    private readonly WindowNavigationState navigation = new();
    private readonly TerminalResizeController resize;
    private Guid? selected => navigation.Selected;
    private TerminalFrame? shown;
    private readonly bool isDiagnostic;
    private bool closing => lifecycle.IsClosing;

    public WorkspaceContext Workspace { get; }
    bool IWorkspaceWindow.IsChangingLayout => restoringMainSnapshot || importingScreen || splitting;
    bool IWorkspaceWindow.IsClosing => closing;
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => CaptureForSave();

    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false)
    {
        lifecycle = new WindowLifecycle(FinishClosingAsync, () => Close());
        resize = new TerminalResizeController(controller, terminal, () => controller.ActiveWriter, 120);
        Workspace = workspace;
        snapshotWriter = new WindowSnapshotWriter(this, QueueFolderWrite);
        isDiagnostic = diagnostic;
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        SystemDecorations = SystemDecorations.BorderOnly;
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
        ToolTip.SetTip(take, "Take input control from the current client.");

        controller.Changed += Refresh;
        controller.OutputChanged += RefreshOutput;
        if (!diagnostic)
            Opened += async (_, _) =>
            {
                await controller.StartAsync();
                if (createDefault && !closing && controller.Connected && tabs.Views.Count == 0) await NewTabAsync();
            };
        Closing += lifecycle.OnClosing;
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
        terminal.Paste += async () => await PasteAsync();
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
        add.IsEnabled = ready && controller.Shells.Count > 0;
        RefreshWorkspace(current);
        UpdateScreenOverview();
        if (tools.Current == "Settings") RefreshSettingsView();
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
            _ => "No session attached"
        };
        status.Text = input.Message is "Input control granted" or "Watching session" ? "" : input.Message;
        role.Foreground = input.Current is { Exited: true } ? ThemeAlert : writing && ready ? Accent : Muted;
        RefreshInputTarget();
        SyncResourceTarget();
        resize.WriterChanged();
        terminal.CanWrite = controller.CanWrite && !controller.Busy;
        RefreshOutput();
        RefreshTerminalStyle(current?.Id);
    }

    private void RefreshOutput()
    {
        if (!ReferenceEquals(shown, controller.Frame))
        {
            shown = controller.Frame;
            terminal.Show(shown);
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

    private async Task PasteAsync()
    {
        if (BlocksTerminalInput || ActivePane is not null || controller.Busy || controller.ActiveWriter is not { } target || Clipboard is null)
            return;
        var operation = terminal.Feedback.Begin();
        try
        {
            var source = await Clipboard.TryGetTextAsync();
            if (string.IsNullOrEmpty(source))
                return;
            var clean = TerminalInput.CleanPaste(source);
            if (clean.Length == 0)
                return;
            var multiline = clean.Contains('\n');
            if (multiline && !await ConfirmAsync("Paste multiple lines?",
                "The shell may execute pasted lines. Continue with the clipboard text?", "Paste"))
                return;
            if (BlocksTerminalInput || ActivePane is not null || controller.Busy || controller.ActiveWriter != target)
                return;
            var text = controller.Frame?.BracketedPaste == true ? "\u001b[200~" + clean + "\u001b[201~"
                : clean.Replace('\n', '\r');
            var written = await controller.WriteAsync(text, target);
            if (controller.ActiveWriter == target)
                terminal.Feedback.Pasted(operation, clean, written);
        }
        catch (Exception exception)
        {
            if (controller.ActiveWriter != target) return;
            terminal.Feedback.Complete(operation, "PASTE FAILED", failed: true);
            controller.SetMessage(exception.Message);
        }
    }

    private Task<bool> ConfirmAsync(string title, string message, string action)
    {
        var cancel = ActionButton("Cancel");
        var accept = ActionButton(action);
        WorkspaceStyle.OutlineAction(cancel, Text, ThemeBorder);
        var emphasis = action == "End terminal" ? ThemeAlert : Accent;
        WorkspaceStyle.OutlineAction(accept, emphasis, emphasis);
        cancel.IsCancel = true;
        cancel.MinWidth = accept.MinWidth = 80;
        var window = new Window
        {
            Title = title, Width = 380, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 16,
                Children =
                {
                    new ScrollViewer
                    {
                        MaxHeight = 320,
                        Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Text, FontSize = 13 }
                    },
                    new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, accept } }
                }
            }
        };
        accept.IsDefault = action != "End terminal" && action != "Delete archive";
        cancel.Click += (_, _) => CloseAlDialog(window);
        accept.Click += (_, _) => CloseAlDialog(window, true);
        return ShowAlDialogAsync<bool>(window, () => cancel.Focus());
    }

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
            var save = FlushPendingLayoutAsync();
            search.Dismiss(false);
            ClearScreens();
            await save;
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

    private static Button ActionButton(string text) => new()
    {
        Content = text, CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 6),
        VerticalAlignment = VerticalAlignment.Center
    };
}
