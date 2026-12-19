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
    private readonly DispatcherTimer resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private IReadOnlyList<SessionInfo>? entries;
    private Guid? selected;
    private TerminalFrame? shown;
    private SessionTarget? resizeOwner;
    private (SessionTarget Target, (int Columns, int Rows) Grid)? pendingResize;
    private readonly bool isDiagnostic;
    private bool closing;
    private bool shutDown;

    public WorkspaceContext Workspace { get; }
    bool IWorkspaceWindow.IsChangingLayout => restoringMainSnapshot || importingScreen || splitting;
    bool IWorkspaceWindow.IsClosing => closing;
    AL.Workspaces.WorkspaceWindowSnapshot? IWorkspaceWindow.CaptureWindow() => CaptureMainWindow();

    public TerminalWindow(bool diagnostic = false) : this(diagnostic, WorkspaceContext.Create()) { }

    internal TerminalWindow(bool diagnostic, WorkspaceContext workspace, bool createDefault = false)
    {
        Workspace = workspace;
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
        Closing += FinishClosing;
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
        resizeTimer.Tick += async (_, _) =>
        {
            resizeTimer.Stop();
            var request = pendingResize;
            pendingResize = null;
            if (request is { } resize)
                await controller.ResizeAsync(resize.Grid, resize.Target);
        };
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
        var nextOwner = controller.ActiveWriter;
        if (nextOwner != resizeOwner)
        {
            resizeTimer.Stop();
            pendingResize = null;
            resizeOwner = nextOwner;
            if (nextOwner.HasValue) QueueResize();
        }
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

    internal bool BlocksTerminalInput => controller.Busy || tools.IsVisible || search.IsVisible || palette.IsVisible || alcPanel.IsVisible;

    private void RestoreWorkspaceFocus()
    {
        if (tools.IsVisible) tools.Focus();
        else if (ActiveController.Current is not null) ActiveTerminal.Focus();
        else if (!start.Focus()) resume.Focus();
    }

    private void RefreshInputTarget()
    {
        RefreshAlcScope();
        var input = ActiveController;
        var target = search.IsVisible ? "Find" : alcPanel.IsVisible ? "Commands" : palette.IsVisible ? "Palette" : tools.Current ?? (input.Current switch
        {
            null => "No session",
            { Exited: true } => "Session ended",
            _ when input.Busy => "Paused",
            { CanWrite: false } => "Read-only",
            _ when input.CanWrite => "Terminal",
            _ => "Synchronizing"
        });
        ShowInputDestination(target);
    }

    private async Task PasteAsync()
    {
        if (BlocksTerminalInput || ActivePane is not null || controller.Busy || controller.ActiveWriter is not { } target || Clipboard is null)
            return;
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
            await controller.WriteAsync(text, target);
        }
        catch (Exception exception)
        {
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
        cancel.Click += (_, _) => window.Close(false);
        accept.Click += (_, _) => window.Close(true);
        window.Opened += (_, _) => cancel.Focus();
        return window.ShowDialog<bool>(this);
    }

    private void QueueResize()
    {
        resizeTimer.Stop();
        pendingResize = controller.ActiveWriter is { } target ? (target, terminal.GridSize) : null;
        if (pendingResize.HasValue) resizeTimer.Start();
    }

    private void FinishClosing(object? sender, WindowClosingEventArgs e)
    {
        if (shutDown)
            return;
        e.Cancel = true;
        BeginClosing();
    }

    private void BeginClosing()
    {
        if (closing)
            return;
        closing = true;
        _ = FinishClosingAsync();
    }

    private async Task FinishClosingAsync()
    {
        samples.Clear();
        resizeTimer.Stop();
        controller.Changed -= Refresh;
        controller.OutputChanged -= RefreshOutput;
        var save = FlushPendingLayoutAsync();
        search.Dismiss(false);
        ClearScreens();
        try
        {
            try
            {
                await save;
                foreach (var tab in layouts.Keys.ToArray()) await DisposeTabPanesAsync(tab);
            }
            finally
            {
                await Task.WhenAll(controller.DisposeAsync().AsTask(), extensionHost.DisposeAsync().AsTask());
            }
        }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Window cleanup failed: {0}", failure.Message);
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                shutDown = true;
                try { Close(); }
                finally { closeCompleted.TrySetResult(); }
            });
        }
    }

    private readonly TaskCompletionSource closeCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task CloseForRestoreRollbackAsync()
    {
        restoringMainSnapshot = true;
        BeginClosing();
        return closeCompleted.Task;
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
