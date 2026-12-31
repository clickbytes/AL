using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The frame of a tool page: heading, purpose, main action, width and scrolling.</summary>
internal class ToolPage : Border
{
    private readonly IBrush muted;
    private readonly DockPanel frame = new();
    private readonly DockPanel header = new() { Margin = new Thickness(0, 0, 0, 16) };
    private readonly Border empty = new() { IsVisible = false };
    private Control? body;
    protected BusyIndicator Activity { get; }

    internal ToolPage(string heading, string purpose, IBrush text, IBrush muted, string? note = null)
    {
        this.muted = muted;
        Padding = new Thickness(WorkspaceStyle.PagePadding);
        var title = new TextBlock
        {
            Name = "ToolPageHeading", Text = heading, Foreground = text, TextWrapping = TextWrapping.Wrap,
            FontSize = WorkspaceStyle.PageHeadingSize, FontWeight = FontWeight.SemiBold
        };
        Activity = new BusyIndicator(text, Line(purpose)) { Name = "ToolActivity" };
        var titles = new StackPanel { Spacing = 4, Children = { title, Activity } };
        if (note is not null) titles.Children.Add(Line(note));
        header.Children.Add(titles);
        DockPanel.SetDock(header, Dock.Top);
        frame.Children.Add(header);
        var column = new ColumnDefinition(GridLength.Star) { MaxWidth = WorkspaceStyle.PageWidth };
        Child = new Grid { ColumnDefinitions = { column }, Children = { frame } };
    }

    /// <param name="action">The main action, at the right of the heading.</param>
    /// <param name="toolbar">Stays visible above the content.</param>
    /// <param name="list">A list on the left, which scrolls itself. The content then holds the details.</param>
    /// <param name="scrolls">False when the content arranges its own scrolling.</param>
    internal void SetBody(Control content, Button? action = null, Control? toolbar = null, Control? list = null,
        bool scrolls = true)
    {
        if (action is not null)
        {
            action.VerticalAlignment = VerticalAlignment.Top;
            action.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            header.Children.Insert(0, action);
        }
        if (toolbar is not null)
        {
            toolbar.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(toolbar, Dock.Top);
            frame.Children.Add(toolbar);
        }
        var scrolled = scrolls ? new ScrollEdgeShadows(new ScrollViewer
        {
            // The scroll bar lies over the right edge of what it scrolls.
            Content = content, Padding = new Thickness(0, 0, WorkspaceStyle.ScrollBarRoom, 0)
        }) : content;
        if (list is null)
        {
            body = scrolled;
        }
        else
        {
            var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("0.45*,*"), Children = { list, scrolled } };
            columns.ColumnDefinitions[0].MinWidth = 200;
            columns.ColumnDefinitions[0].MaxWidth = WorkspaceStyle.PageListWidth;
            Grid.SetColumn(scrolled, 1);
            body = columns;
        }
        frame.Children.Add(new Grid { Children = { body, empty } });
    }

    /// <summary>Shows one block in place of the content. Null brings the content back.</summary>
    internal void ShowEmpty(Control? state)
    {
        empty.Child = state;
        empty.IsVisible = state is not null;
        if (body is not null) body.IsVisible = state is null;
    }

    private TextBlock Line(string value) => WorkspaceStyle.Label(value, muted);
}
