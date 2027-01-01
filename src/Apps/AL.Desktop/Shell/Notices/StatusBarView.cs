using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <param name="Destination">Where keys go when that is not a terminal, or null.</param>
internal sealed record StatusBarState(string? Destination, Notice? Notice, int Background, bool HostOffline,
    bool Reconnecting, int Unseen = 0);

/// <summary>The brushes of the window. A window that changes theme changes their colours.</summary>
internal sealed record StatusBarBrushes(IBrush Surface, IBrush Border, IBrush Text, IBrush Muted, IBrush Success,
    IBrush Warning, IBrush Failure);

/// <summary>Draws the status bar and the notice history. What it shows is decided by the window.</summary>
internal sealed class StatusBarView : Border
{
    private const double HistoryWidth = 460;
    private const double HistoryHeight = 320;

    private readonly StatusBarBrushes brushes;
    private readonly TextBlock destination = Line("WorkspaceInputTarget");
    private readonly Grid notice = new()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly ContentControl mark = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock message = Line("WorkspaceStatusMessage");
    private readonly Button action;
    private readonly Button dismiss;
    private readonly Button background;
    private readonly StackPanel offline;
    private readonly Button reconnect;
    private readonly Button history;
    private readonly ITimer expiry;
    private StatusBarState? shown;
    private Window? host;
    private bool stopped;

    internal event Action? Reconnect;
    internal event Action? Dismiss;
    internal event Action? BackgroundRequested;
    internal event Action? HistoryRequested;
    internal event Action<NoticeAction>? ActionRequested;
    /// <summary>The time of the shown notice is over.</summary>
    internal event Action? Expired;
    internal BusyIndicator Activity { get; }
    internal Button Ask { get; }

    internal StatusBarView(StatusBarBrushes brushes, Control? waiting = null, TimeProvider? time = null,
        bool showAsk = true)
    {
        this.brushes = brushes;
        Name = "WorkspaceStatusBar";
        Background = brushes.Surface;
        BorderBrush = brushes.Border;
        BorderThickness = new Thickness(0, 1, 0, 0);
        destination.Foreground = brushes.Text;
        destination.Margin = new Thickness(10, 0);
        destination.MaxWidth = 265;
        Activity = new BusyIndicator(brushes.Text, concurrent: true) { Name = "WorkspaceActivity", MaxWidth = 244 };
        Activity.Tapped += (_, _) => { if (Activity.Summary is not null) HistoryRequested?.Invoke(); };

        action = BarButton("NoticeAction");
        dismiss = BarButton("DismissNotice");
        dismiss.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
        Describe(dismiss, "Dismiss notice");
        mark.Margin = new Thickness(10, 0, 0, 0);
        message.Margin = new Thickness(6, 0);
        Grid.SetColumn(message, 1);
        Grid.SetColumn(action, 2);
        Grid.SetColumn(dismiss, 3);
        notice.Children.AddRange([mark, message, action, dismiss]);
        action.Click += (_, _) => { if (shown?.Notice?.Action is { } offered) ActionRequested?.Invoke(offered); };
        dismiss.Click += (_, _) => Dismiss?.Invoke();

        background = BarButton("BackgroundTerminals");
        background.Click += (_, _) => BackgroundRequested?.Invoke();
        var lost = Line("HostOffline");
        lost.Text = "Session host offline";
        lost.Foreground = brushes.Warning;
        lost.Margin = new Thickness(8, 0, 2, 0);
        reconnect = BarButton("ReconnectHost");
        reconnect.Content = "Reconnect";
        Describe(reconnect, "Reconnect to the session host");
        reconnect.Click += (_, _) => Reconnect?.Invoke();
        offline = new StackPanel { Orientation = Orientation.Horizontal, Children = { lost, reconnect } };
        history = BarButton("NoticeHistory");
        history.Content = "Notices";
        Describe(history, "Notices");
        history.Click += (_, _) => HistoryRequested?.Invoke();
        Ask = BarButton("QuickAskLauncher");
        Ask.Content = "Ask AL";
        Ask.Foreground = brushes.Success;
        Describe(Ask, "Ask AL");
        // The callback can come from a pool thread, and after the window has closed.
        expiry = (time ?? TimeProvider.System).CreateTimer(_ => Dispatcher.UIThread.Post(() =>
        {
            if (!stopped) Expired?.Invoke();
        }), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        var row = new DockPanel { Height = WorkspaceStyle.BarHeight };
        foreach (var control in new[] { showAsk ? Ask : null, history, offline, background, waiting })
        {
            if (control is null) continue;
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
        }
        DockPanel.SetDock(destination, Dock.Left);
        row.Children.Add(destination);
        DockPanel.SetDock(Activity, Dock.Left);
        row.Children.Add(Activity);
        row.Children.Add(notice);
        Child = row;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        host = TopLevel.GetTopLevel(this) as Window;
        if (host is not null) host.Closed += Stop;
    }

    // Closing a window does not detach its content, so the window says when the timer is over.
    private void Stop(object? sender, EventArgs e)
    {
        stopped = true;
        Activity.Clear();
        if (host is not null) host.Closed -= Stop;
        expiry.Dispose();
    }

    internal void Show(StatusBarState state, TimeSpan? expiresIn)
    {
        // A timer can fire a little early, which would find the notice still there.
        if (!stopped)
            expiry.Change(expiresIn is { } left ? left + TimeSpan.FromMilliseconds(50) : Timeout.InfiniteTimeSpan,
                Timeout.InfiniteTimeSpan);
        if (state == shown) return;
        var previous = shown?.Notice;
        if (shown?.Unseen != state.Unseen)
        {
            history.Content = state.Unseen == 0 ? "Notices" : $"Notices · {state.Unseen}";
            Describe(history, state.Unseen == 0 ? "Notices" : $"Notices · {state.Unseen} new behind the pinned error");
        }
        shown = state;
        destination.Text = state.Destination;
        ToolTip.SetTip(destination, state.Destination);
        destination.IsVisible = state.Destination is not null;
        background.IsVisible = state.Background > 0;
        background.Content = $"{state.Background} in background";
        Describe(background, $"{state.Background} in background. Open Explorer");
        offline.IsVisible = state.HostOffline;
        reconnect.IsEnabled = !state.Reconnecting;
        if (state.HostOffline)
            OperationButtonState.SetLabel(reconnect, "Reconnect", state.Reconnecting ? "Reconnecting…" : null,
                idleAutomationName: "Reconnect to the session host");
        notice.IsVisible = state.Notice is not null;
        // Only a new notice is written, so that a screen reader says it once.
        if (ReferenceEquals(previous, state.Notice)) return;
        if (state.Notice is not { } current)
        {
            message.Text = null;
            return;
        }
        AutomationProperties.SetLiveSetting(message, current.Severity == NoticeSeverity.Failure
            ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        mark.Content = SeverityMark(current.Severity);
        AutomationProperties.SetName(message, Spoken(current));
        message.Text = current.Text;
        message.Foreground = current.Severity == NoticeSeverity.Failure ? brushes.Failure : brushes.Text;
        ToolTip.SetTip(message, current.Text);
        action.IsVisible = current.Action is not null;
        action.Content = current.Action?.Label;
        if (current.Action is { } offered) Describe(action, offered.Label);
        dismiss.IsVisible = current.Severity == NoticeSeverity.Failure;
    }

    /// <summary>
    /// Opens the history above its button with the keys in the list. Esc closes it and gives them back.
    /// </summary>
    internal void ShowHistory(IReadOnlyList<Notice> notices)
    {
        var previous = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var rows = new ListBox
        {
            Name = "NoticeList", MaxHeight = HistoryHeight, Background = Brushes.Transparent,
            SelectionMode = SelectionMode.Single
        };
        AutomationProperties.SetName(rows, "Notices, newest first");
        // A long notice wraps instead of scrolling sideways.
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        var flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedRight };

        void Close()
        {
            flyout.Hide();
            previous?.Focus();
        }

        void Run(NoticeAction offered)
        {
            Close();
            ActionRequested?.Invoke(offered);
        }

        foreach (var item in notices) rows.Items.Add(HistoryRow(item, Run));
        var active = WorkspaceStyle.Label("", brushes.Text);
        active.Name = "NoticeActivity";
        active.TextWrapping = TextWrapping.Wrap;
        active.Margin = new Thickness(4, 2, 4, 8);
        active.MaxLines = 5;
        void ShowOperations()
        {
            active.IsVisible = Activity.Summary is not null;
            active.Text = active.IsVisible ? $"In progress{Environment.NewLine}{Activity.Summary}" : "";
        }
        ShowOperations();
        flyout.Opened += (_, _) => Activity.SummaryChanged += ShowOperations;
        flyout.Closed += (_, _) => Activity.SummaryChanged -= ShowOperations;
        DockPanel.SetDock(active, Dock.Top);
        var log = new DockPanel { Children = { active } };
        log.Children.Add(notices.Count == 0 ? WorkspaceStyle.Label("No notices yet.", brushes.Muted) : rows);
        var content = new Border
        {
            Background = brushes.Surface, Padding = new Thickness(8), Width = HistoryWidth,
            Child = log,
            Focusable = notices.Count == 0
        };
        content.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            // Enter on a row runs the action that the row offers.
            else if (e.Key == Key.Enter && e.Source is ListBoxItem { Tag: NoticeAction offered })
            {
                e.Handled = true;
                Run(offered);
            }
        }, RoutingStrategies.Tunnel);
        flyout.Content = content;
        flyout.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (notices.Count == 0) content.Focus();
            else
            {
                rows.SelectedIndex = 0;
                rows.ContainerFromIndex(0)?.Focus(NavigationMethod.Directional);
            }
        }, DispatcherPriority.Loaded);
        flyout.ShowAt(history);
    }

    private ListBoxItem HistoryRow(Notice item, Action<NoticeAction> run)
    {
        var at = WorkspaceStyle.Label(item.At.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture), brushes.Muted);
        var severity = SeverityMark(item.Severity);
        var text = WorkspaceStyle.Label(item.Text, brushes.Text);
        text.TextWrapping = TextWrapping.Wrap;
        at.VerticalAlignment = severity.VerticalAlignment = VerticalAlignment.Top;
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(severity, 1);
        Grid.SetColumn(text, 2);
        line.Children.AddRange([at, severity, text]);
        var row = new ListBoxItem
        {
            Content = line, Padding = new Thickness(4, 3), Tag = item.Action,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(row, Spoken(item));
        if (item.Action is { } offered)
        {
            var button = BarButton("NoticeHistoryAction");
            button.Content = offered.Label;
            button.VerticalAlignment = VerticalAlignment.Top;
            Describe(button, offered.Label);
            button.Click += (_, _) => run(offered);
            Grid.SetColumn(button, 3);
            line.Children.Add(button);
        }
        return row;
    }

    private static string Spoken(Notice item) =>
        item.Severity == NoticeSeverity.Information ? item.Text : $"{item.Severity}: {item.Text}";

    private Control SeverityMark(NoticeSeverity severity)
    {
        var (icon, brush) = severity switch
        {
            NoticeSeverity.Success => (WorkspaceIcon.AgentDone, brushes.Success),
            NoticeSeverity.Warning => (WorkspaceIcon.AgentFailed, brushes.Warning),
            NoticeSeverity.Failure => (WorkspaceIcon.Failure, brushes.Failure),
            _ => (WorkspaceIcon.Information, brushes.Muted)
        };
        var glyph = WorkspaceStyle.Icon(icon);
        glyph.SetValue(TextElement.ForegroundProperty, brush);
        ToolTip.SetTip(glyph, severity.ToString());
        return glyph;
    }

    private Button BarButton(string name)
    {
        var button = new Button { Name = name };
        WorkspaceStyle.Compact(button);
        button.Height = WorkspaceStyle.BarHeight;
        button.Foreground = brushes.Text;
        return button;
    }

    private static void Describe(Button button, string name)
    {
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
    }

    private static TextBlock Line(string name) => new()
    {
        Name = name, FontSize = WorkspaceStyle.FontSize, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
}
