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
    private readonly TextBlock empty;
    private readonly Button create;
    private readonly StackPanel emptyBlock = new() { Spacing = 8, Margin = new Thickness(8), IsVisible = false };
    private IReadOnlyList<SessionSummary> sessions = [];
    private bool showing;

    internal event Action? SelectionChanged;
    internal event Action? NewSession;

    internal SessionListView(IBrush text, IBrush muted, IBrush border)
    {
        AutomationProperties.SetName(search, "Search sessions");
        search.Foreground = text;
        search.BorderBrush = border;
        search.Margin = new Thickness(0, 8, 8, 4);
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
        empty = WorkspaceStyle.Label("", muted);
        empty.TextWrapping = TextWrapping.Wrap;
        create = WorkspaceButtonStyle.CreateOutline("New session…", text, border, "EmptyNewSession");
        create.Click += (_, _) => NewSession?.Invoke();
        emptyBlock.Children.Add(empty);
        emptyBlock.Children.Add(create);
        SetDock(search, Dock.Top);
        Children.Add(search);
        Children.Add(new Grid { Children = { list, emptyBlock } });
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
        list.ItemsSource = shown;
        list.SelectedItem = shown.FirstOrDefault(session => session.Id == preferred) ?? shown.FirstOrDefault();
        showing = false;
        emptyBlock.IsVisible = shown.Length == 0;
        empty.Text = sessions.Count == 0 ? "No saved sessions yet." : $"No sessions match “{term}”.";
        create.IsVisible = sessions.Count == 0;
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
