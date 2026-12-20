using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class TerminalSearchPanel : Border
{
    private readonly TextBox query = new()
    {
        Name = "TerminalSearchQuery", Watermark = "Find in this terminal",
        MinWidth = 0, MinHeight = 0, Height = 22, FontSize = WorkspaceStyle.FontSize,
        Padding = new Thickness(6, 0), VerticalContentAlignment = VerticalAlignment.Center,
        BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0)
    };
    private readonly TextBlock status = new()
    {
        Name = "TerminalSearchStatus", VerticalAlignment = VerticalAlignment.Center,
        FontSize = WorkspaceStyle.FontSize, Margin = new Thickness(6, 0), TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly Button previous = Action(WorkspaceIcon.ChevronUp, "Previous match (Enter)");
    private readonly Button next = Action(WorkspaceIcon.ChevronDown, "Next match (Shift+Enter)");
    private readonly Button close = Action(WorkspaceIcon.Close, "Close search (Escape)");
    private readonly Button earlier = new() { Content = "Earlier", IsVisible = false };
    private IReadOnlyList<CellSelection> matches = [];
    private TerminalView? target;
    private TerminalView? loadingEarlierFor;
    private int selected = -1;
    private long revision;

    internal event Action? Dismissed;

    internal TerminalSearchPanel()
    {
        Name = "TerminalSearch";
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        BorderThickness = new Thickness(1, 0, 0, 1);
        ClipToBounds = true;
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto,Auto") };
        const string searching = "Searching…";
        WorkspaceButtonStyle.SetIcon(earlier, WorkspaceIcon.History);
        WorkspaceStyle.Compact(earlier);
        OperationButtonState.ReserveWidth(earlier, searching);
        AutomationProperties.SetName(earlier, "Search earlier rows");
        ToolTip.SetTip(earlier, "Search earlier pages until a match. Counts cover loaded rows only.");
        earlier.Click += async (_, _) =>
        {
            if (!earlier.IsEnabled || target is not { } view) return;
            loadingEarlierFor = view;
            earlier.IsEnabled = false;
            var search = revision;
            var previousCount = view.SearchFrame?.History.Length ?? 0;
            bool Current() => target == view && search == revision;
            using var feedback = OperationButtonState.Begin(earlier, searching);
            try { await view.LoadEarlierAsync(find: query.Text, stillCurrent: Current); }
            finally
            {
                loadingEarlierFor = null;
                earlier.IsEnabled = true;
                earlier.IsVisible = target?.CanLoadEarlier == true;
            }
            if (!Current()) return;
            var added = (view.SearchFrame?.History.Length ?? 0) - previousCount;
            for (int i = matches.Count - 1; i >= 0; i--)
                if (matches[i].First.Row < added)
                {
                    selected = i;
                    UpdateSelection(reveal: true);
                    break;
                }
        };
        foreach (var item in new Control[] { query, status, earlier, previous, next, close })
        {
            Grid.SetColumn(item, line.Children.Count);
            line.Children.Add(item);
        }
        Child = line;
        AutomationProperties.SetName(query, "Find in available terminal history");
        query.TextChanged += (_, _) =>
        {
            revision++;
            Refresh(target?.SearchFrame, keepMatch: false);
        };
        previous.Click += (_, _) => Move(-1);
        next.Click += (_, _) => Move(1);
        close.Click += (_, _) => Dismiss();
    }

    private static Button Action(WorkspaceIcon icon, string label)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Content = WorkspaceStyle.Icon(icon);
        button.Width = 22;
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }

    private void Place(object? sender, EventArgs e)
    {
        if (target is not { } terminal || Parent is not Control layer ||
            terminal.TranslatePoint(default, layer) is not { } origin) return;
        var right = Math.Max(0, layer.Bounds.Width - origin.X - terminal.Bounds.Width);
        var width = Math.Max(0, Math.Min(315, terminal.Bounds.Width));
        Width = width;
        status.Width = Math.Clamp(width - 160, 24, 64);
        status.IsVisible = width >= 125;
        SetStatus();
        Margin = new Thickness(0, Math.Max(0, origin.Y), right, 0);
    }

    internal void Open(TerminalView terminal, string scope = "Terminal")
    {
        if (target != terminal)
        {
            Dismiss(restoreFocus: false);
            target = terminal;
            terminal.SearchFrameChanged += FrameChanged;
            terminal.LayoutUpdated += Place;
        }
        var theme = terminal.ColorTheme;
        Background = Brush.Parse(theme.Surface);
        BorderBrush = Brush.Parse(theme.Border);
        query.Background = Brush.Parse(theme.Background);
        query.Foreground = status.Foreground = earlier.Foreground = previous.Foreground = next.Foreground = close.Foreground = Brush.Parse(theme.Text);
        AutomationProperties.SetName(this, $"Find in {scope}");
        ToolTip.SetTip(query, $"Find in {scope}");
        Place(null, EventArgs.Empty);
        IsVisible = true;
        Refresh(terminal.SearchFrame, keepMatch: false);
        query.Focus();
        query.SelectAll();
    }

    internal void Dismiss(bool restoreFocus = true)
    {
        revision++;
        if (target is not { } terminal)
            return;
        terminal.SearchFrameChanged -= FrameChanged;
        terminal.LayoutUpdated -= Place;
        target = null;
        terminal.HighlightSearch(null);
        IsVisible = false;
        query.Text = string.Empty;
        matches = [];
        selected = -1;
        if (restoreFocus)
            terminal.Focus();
        Dismissed?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
        else if (e.Key == Key.Enter && e.Source == query)
        {
            e.Handled = true;
            Move(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : -1);
        }
    }

    private void FrameChanged(TerminalFrame? frame)
    {
        Refresh(frame, keepMatch: true);
    }

    private void Refresh(TerminalFrame? frame, bool keepMatch)
    {
        earlier.IsVisible = target is not null &&
            (loadingEarlierFor is null ? target.CanLoadEarlier : target == loadingEarlierFor);
        var old = selected >= 0 && keepMatch ? matches[selected] : (CellSelection?)null;
        var value = query.Text ?? string.Empty;
        matches = TerminalSearch.Find(frame, value);
        selected = matches.Count - 1;
        if (old is { } wanted)
        {
            for (var i = 0; i < matches.Count; i++)
            {
                if (matches[i] != wanted)
                    continue;
                selected = i;
                break;
            }
        }
        UpdateSelection(reveal: old is null || selected < 0 || matches[selected] != old);
    }

    private void Move(int direction)
    {
        if (matches.Count == 0)
            return;
        selected = (selected + direction + matches.Count) % matches.Count;
        UpdateSelection(reveal: true);
    }

    private void UpdateSelection(bool reveal)
    {
        previous.IsEnabled = next.IsEnabled = matches.Count > 1;
        SetStatus();
        target?.HighlightSearch(selected >= 0 ? matches[selected] : null, reveal);
    }

    private void SetStatus()
    {
        var description = selected < 0
            ? string.IsNullOrEmpty(query.Text) ? "" : "No matches in loaded rows"
            : $"{selected + 1} of {matches.Count}";
        var shortText = selected < 0 ? "0" : $"{selected + 1}/{matches.Count}";
        status.Text = status.Width < 60 && description.Length > 0 ? shortText : description;
        AutomationProperties.SetName(status, description);
        ToolTip.SetTip(status, description);
    }
}
