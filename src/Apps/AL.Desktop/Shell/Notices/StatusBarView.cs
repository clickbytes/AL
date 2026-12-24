using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <param name="Destination">Where keys go when that is not a terminal, or null.</param>
internal sealed record StatusBarState(string? Destination, Notice? Notice, int Background, bool HostOffline,
    bool Reconnecting);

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
    private readonly DispatcherTimer expiry = new();
    private StatusBarState? shown;

    internal event Action? Reconnect;
    internal event Action? Dismiss;
    internal event Action? BackgroundRequested;
    internal event Action? HistoryRequested;
    internal event Action<NoticeAction>? ActionRequested;
    /// <summary>The time of the shown notice is over.</summary>
    internal event Action? Expired;

    internal StatusBarView(StatusBarBrushes brushes, Control? waiting = null)
    {
        this.brushes = brushes;
        Name = "WorkspaceStatusBar";
        Background = brushes.Surface;
        BorderBrush = brushes.Border;
        BorderThickness = new Thickness(0, 1, 0, 0);
        destination.Foreground = brushes.Text;
        destination.Margin = new Thickness(10, 0);
        destination.MaxWidth = 265;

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
        expiry.Tick += (_, _) =>
        {
            expiry.Stop();
            Expired?.Invoke();
        };
        DetachedFromVisualTree += (_, _) => expiry.Stop();

        var row = new DockPanel { Height = WorkspaceStyle.BarHeight };
        foreach (var control in new[] { history, offline, background, waiting })
        {
            if (control is null) continue;
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
        }
        DockPanel.SetDock(destination, Dock.Left);
        row.Children.Add(destination);
        row.Children.Add(notice);
        Child = row;
    }

    internal void Show(StatusBarState state, TimeSpan? expiresIn)
    {
        expiry.Stop();
        if (expiresIn is { } left)
        {
            // A timer can fire a little early, which would find the notice still there.
            expiry.Interval = left + TimeSpan.FromMilliseconds(50);
            expiry.Start();
        }
        if (state == shown) return;
        var previous = shown?.Notice;
        shown = state;
        destination.Text = state.Destination;
        destination.IsVisible = state.Destination is not null;
        background.IsVisible = state.Background > 0;
        background.Content = $"{state.Background} in background";
        Describe(background, $"{state.Background} in background. Open Explorer");
        offline.IsVisible = state.HostOffline;
        reconnect.IsEnabled = !state.Reconnecting;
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

    /// <summary>Opens the history above its button.</summary>
    internal void ShowHistory(IReadOnlyList<Notice> notices)
    {
        var rows = new StackPanel { Name = "NoticeList", Spacing = 6 };
        var flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedRight };
        if (notices.Count == 0) rows.Children.Add(WorkspaceStyle.Label("No notices yet.", brushes.Muted));
        foreach (var item in notices)
        {
            var at = WorkspaceStyle.Label(item.At.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture), brushes.Muted);
            var severity = SeverityMark(item.Severity);
            var text = WorkspaceStyle.Label(item.Text, brushes.Text);
            AutomationProperties.SetName(text, Spoken(item));
            at.VerticalAlignment = severity.VerticalAlignment = VerticalAlignment.Top;
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 8 };
            Grid.SetColumn(severity, 1);
            Grid.SetColumn(text, 2);
            line.Children.AddRange([at, severity, text]);
            if (item.Action is { } offered)
            {
                var button = BarButton("NoticeHistoryAction");
                button.Content = offered.Label;
                button.VerticalAlignment = VerticalAlignment.Top;
                Describe(button, offered.Label);
                button.Click += (_, _) =>
                {
                    flyout.Hide();
                    ActionRequested?.Invoke(offered);
                };
                Grid.SetColumn(button, 3);
                line.Children.Add(button);
            }
            rows.Children.Add(line);
        }
        flyout.Content = new Border
        {
            Background = brushes.Surface, Padding = new Thickness(8), Width = HistoryWidth,
            Child = new ScrollViewer { MaxHeight = HistoryHeight, Content = rows }
        };
        flyout.ShowAt(history);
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
