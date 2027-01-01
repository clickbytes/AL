using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The saved sessions with a search by name.</summary>
internal sealed class SessionListView : DockPanel
{
    private readonly TextBox search = new() { Name = "SessionSearch", Watermark = "Search sessions" };
    private readonly ListBox list = new() { Name = "FullSessionList", Background = Brushes.Transparent };
    private readonly TextBlock noMatch;
    private IReadOnlyList<SessionSummary> sessions = [];
    private bool showing;

    internal event Action? SelectionChanged;

    internal SessionListView(IBrush text, IBrush muted, IBrush border)
    {
        AutomationProperties.SetName(search, "Search sessions");
        search.Foreground = text;
        search.BorderBrush = border;
        search.Margin = new Thickness(0, 0, 8, 4);
        search.TextChanged += (_, _) => Filter(Selected?.Id);
        list.Foreground = text;
        AutomationProperties.SetName(list, "Sessions");
        list.ItemTemplate = new FuncDataTemplate<SessionSummary>((session, _) =>
        {
            if (session is null) return new TextBlock();
            var name = Line(session.Name, text);
            name.FontWeight = FontWeight.SemiBold;
            var row = new StackPanel { Margin = new Thickness(0, 3), Children = { name, Line(session.State, muted) } };
            if (session.LastUsed is { } used)
            {
                var date = Line(used.ToLocalTime().ToString("g"), muted);
                date.HorizontalAlignment = HorizontalAlignment.Left;
                ToolTip.SetTip(date, "Last saved");
                row.Children.Add(date);
            }
            return row;
        });
        list.SelectionChanged += (_, _) =>
        {
            if (!showing) SelectionChanged?.Invoke();
        };
        noMatch = WorkspaceStyle.Label("", muted);
        noMatch.Margin = new Thickness(8);
        noMatch.VerticalAlignment = VerticalAlignment.Top;
        SetDock(search, Dock.Top);
        Children.Add(search);
        Children.Add(new Grid { Children = { list, noMatch } });
    }

    internal SessionSummary? Selected => list.SelectedItem as SessionSummary;

    internal void Show(IReadOnlyList<SessionSummary> read, Guid? preferred)
    {
        sessions = read;
        Filter(preferred);
    }

    private void Filter(Guid? preferred)
    {
        var term = search.Text?.Trim() ?? "";
        var shown = sessions.Where(session => session.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        var before = Selected;
        showing = true;
        var previousIndex = list.SelectedIndex;
        list.ItemsSource = shown;
        var fallback = before is not null && preferred == before.Id && !sessions.Any(item => item.Id == before.Id)
            ? Math.Min(previousIndex, shown.Length - 1) : 0;
        list.SelectedItem = shown.FirstOrDefault(session => session.Id == preferred) ?? shown.ElementAtOrDefault(fallback);
        showing = false;
        noMatch.IsVisible = shown.Length == 0 && sessions.Count > 0;
        noMatch.Text = $"No sessions match “{term}”.";
        if (before != Selected) SelectionChanged?.Invoke();
    }

    private static TextBlock Line(string value, IBrush color)
    {
        var line = WorkspaceStyle.Label(value, color);
        line.TextWrapping = TextWrapping.NoWrap;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        return line;
    }
}
