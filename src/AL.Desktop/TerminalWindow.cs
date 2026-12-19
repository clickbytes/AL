using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class TerminalWindow : Window
{
    private static readonly IBrush Surface = Brush.Parse("#20252E");
    private static readonly IBrush Text = Brush.Parse("#E1E9F1");
    private static readonly IBrush Muted = Brush.Parse("#AEBECD");
    private static readonly IBrush Accent = Brush.Parse("#91DEC5");
    private readonly TerminalView terminal = new();
    private readonly SessionController controller = new();
    private readonly StackPanel sessions = new() { Spacing = 6 };
    private readonly TextBlock status = Label("", 12, Muted);
    private readonly TextBlock heading = Label("Terminal", 15, Text, FontWeight.SemiBold);
    private readonly TextBlock role = Label("", 12, Accent);
    private readonly Button pwsh = ActionButton("+ PowerShell 7");
    private readonly Button powershell = ActionButton("+ PowerShell");
    private readonly Button cmd = ActionButton("+ CMD");
    private readonly Button connect = ActionButton("Connect");
    private readonly Button take = ActionButton("Take control");
    private readonly Button detach = ActionButton("Detach");
    private readonly Button end = ActionButton("End session");
    private readonly DispatcherTimer resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private IReadOnlyList<SessionInfo>? entries;
    private Guid? selected;
    private TerminalFrame? shown;
    private (Guid Id, long Epoch)? resizeOwner;
    private bool closing;
    private bool shutDown;

    public TerminalWindow(bool diagnostic = false)
    {
        Title = "AL’s Terminal";
        Width = 1040;
        Height = 680;
        MinWidth = 740;
        MinHeight = 440;
        Background = Brush.Parse("#13171D");
        Content = Layout();
        ToolTip.SetTip(detach, "Keep the shell running and release control.");
        ToolTip.SetTip(end, "Stop the shell and all its child processes.");
        ToolTip.SetTip(take, "Take input control from the current client.");

        controller.Changed += Refresh;
        if (!diagnostic)
            Opened += async (_, _) => await controller.StartAsync();
        Closing += FinishClosing;
        connect.Click += async (_, _) => await controller.StartAsync();
        pwsh.Click += async (_, _) => await CreateAsync("pwsh");
        powershell.Click += async (_, _) => await CreateAsync("powershell");
        cmd.Click += async (_, _) => await CreateAsync("cmd");
        take.Click += async (_, _) => { await controller.TakeAsync(); terminal.Focus(); };
        detach.Click += async (_, _) => await controller.DetachAsync();
        end.Click += async (_, _) => await EndAsync();
        terminal.Input += async text =>
        {
            if (controller.Current is { CanWrite: true } session)
                await controller.WriteAsync(text, session.Id, session.Epoch);
        };
        terminal.Paste += async () => await PasteAsync();
        terminal.SizeChanged += (_, _) => QueueResize();
        resizeTimer.Tick += async (_, _) =>
        {
            resizeTimer.Stop();
            await controller.ResizeAsync(terminal.GridSize);
        };
        Refresh();
    }

    internal SessionController Controller => controller;
    internal TerminalView Terminal => terminal;

    private Grid Layout()
    {
        var brand = Label("AL’s Terminal", 19, Text, FontWeight.SemiBold);
        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Center };
        toolbar.Children.Add(brand);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { connect, powershell, pwsh, cmd } };
        Grid.SetColumn(actions, 1);
        toolbar.Children.Add(actions);
        var list = new DockPanel { LastChildFill = true };
        var listHeader = Label("Sessions", 14, Text, FontWeight.SemiBold);
        listHeader.Margin = new Thickness(0, 0, 0, 12);
        DockPanel.SetDock(listHeader, Dock.Top);
        list.Children.Add(listHeader);
        list.Children.Add(new ScrollViewer { Content = sessions, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });

        var panelHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        panelHeader.Children.Add(new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { heading, role } });
        var panelActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { take, detach, end } };
        Grid.SetColumn(panelActions, 1);
        panelHeader.Children.Add(panelActions);
        var panel = new DockPanel { LastChildFill = true };
        var header = new Border { Background = Surface, Padding = new Thickness(14, 8), Child = panelHeader };
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        panel.Children.Add(terminal);

        var root = new Grid
        {
            Margin = new Thickness(16, 10),
            ColumnDefinitions = new ColumnDefinitions("186,*"),
            RowDefinitions = new RowDefinitions("46,*,28"),
        };
        var sidebar = new Border
        {
            Background = Surface, CornerRadius = new CornerRadius(8), Padding = new Thickness(12),
            Margin = new Thickness(0, 8, 10, 0), Child = list
        };
        var pane = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Margin = new Thickness(0, 8, 0, 0), Child = panel };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(status);
        var shortcuts = Label("Ctrl+Shift+V paste  ·  Shift+PgUp history", 11, Muted);
        Grid.SetColumn(shortcuts, 1);
        footer.Children.Add(shortcuts);
        Grid.SetColumnSpan(toolbar, 2);
        Grid.SetColumnSpan(footer, 2);
        Grid.SetRow(sidebar, 1);
        Grid.SetRow(pane, 1);
        Grid.SetColumn(pane, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(toolbar);
        root.Children.Add(sidebar);
        root.Children.Add(pane);
        root.Children.Add(footer);
        return root;
    }

    private void Refresh()
    {
        var current = controller.Current;
        var writing = controller.CanWrite;
        var ready = controller.Connected && !controller.Busy;
        connect.IsVisible = !controller.Connected;
        connect.IsEnabled = !controller.Busy;
        powershell.IsEnabled = ready && controller.Shells.Contains("powershell");
        cmd.IsEnabled = ready && controller.Shells.Contains("cmd");
        pwsh.IsVisible = controller.Shells.Contains("pwsh");
        pwsh.IsEnabled = ready;
        powershell.Content = controller.Connected && !controller.Shells.Contains("powershell")
            ? "PowerShell unavailable" : "+ PowerShell";
        cmd.Content = controller.Connected && !controller.Shells.Contains("cmd") ? "CMD unavailable" : "+ CMD";
        take.IsEnabled = ready && current is { CanWrite: false, Exited: false };
        detach.IsEnabled = ready && current is not null;
        end.IsEnabled = ready && writing;
        heading.Text = current is null ? "Terminal" : ShellName(current.Shell);
        role.Text = current switch
        {
            { Exited: true } => "Exited",
            { CanWrite: true } => writing ? "In control" : "Synchronizing…",
            not null => "Observer",
            _ => "No session attached"
        };
        status.Text = controller.Message;
        (Guid Id, long Epoch)? nextOwner = writing && current is not null ? (current.Id, current.Epoch) : null;
        if (nextOwner != resizeOwner)
        {
            resizeTimer.Stop();
            resizeOwner = nextOwner;
            if (nextOwner.HasValue) QueueResize();
        }
        terminal.CanWrite = writing;
        if (!ReferenceEquals(shown, controller.Frame))
        {
            shown = controller.Frame;
            terminal.Show(shown);
        }
        RefreshSessions(current);
    }

    private void RefreshSessions(SessionInfo? current)
    {
        if (!ReferenceEquals(entries, controller.Sessions) || selected != current?.Id)
        {
            entries = controller.Sessions;
            selected = current?.Id;
            sessions.Children.Clear();
            if (entries.Count == 0)
                sessions.Children.Add(Label("No sessions", 12, Muted));
            foreach (var item in entries)
            {
                var button = ActionButton("");
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                if (item.Id == selected)
                    button.Background = Brush.Parse("#34504D");
                button.Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        Label(ShellName(item.Shell), 13, Text, FontWeight.SemiBold),
                        Label(item.Exited ? "Exited" : $"PID {item.ProcessId}", 11, Muted)
                    }
                };
                button.Click += async (_, _) =>
                {
                    await controller.AttachAsync(item.Id);
                    terminal.Focus();
                };
                sessions.Children.Add(button);
            }
        }
        sessions.IsEnabled = !controller.Busy;
    }

    private async Task CreateAsync(string shell)
    {
        await controller.CreateAsync(shell, terminal.GridSize);
        terminal.Focus();
    }

    private async Task EndAsync()
    {
        if (controller.Current is not { CanWrite: true } session)
            return;
        if (await ConfirmAsync("End session?", "The shell and its child processes will be terminated.", "End session"))
            await controller.CloseAsync(session.Id, session.Epoch);
    }

    private async Task PasteAsync()
    {
        if (!controller.CanWrite || controller.Current is not { } session || Clipboard is null)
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
            if (!controller.CanWrite || controller.Current?.Id != session.Id || controller.Current.Epoch != session.Epoch)
                return;
            var text = controller.Frame?.BracketedPaste == true ? "\u001b[200~" + clean + "\u001b[201~"
                : clean.Replace('\n', '\r');
            await controller.WriteAsync(text, session.Id, session.Epoch);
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
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Text, FontSize = 14 },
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
        resizeTimer.Start();
    }

    private async void FinishClosing(object? sender, WindowClosingEventArgs e)
    {
        if (shutDown)
            return;
        e.Cancel = true;
        if (closing)
            return;
        closing = true;
        resizeTimer.Stop();
        controller.Changed -= Refresh;
        await controller.DisposeAsync();
        shutDown = true;
        Close();
    }

    private static string ShellName(string shell) => shell switch
    {
        "powershell" => "PowerShell",
        "pwsh" => "PowerShell 7",
        _ => "Command Prompt"
    };

    private static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    private static Button ActionButton(string text) => new()
    {
        Content = text, CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 6),
        VerticalAlignment = VerticalAlignment.Center
    };
}
