using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal enum OverviewAction { Show, End }

internal static class OverviewTerminalRow
{
    internal static Control Build(SessionOverviewRow row, IBrush text, IBrush muted, IBrush alert,
        AgentStateBrushes agents, Func<SessionOverviewRow, OverviewAction, Task> invoke)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var label = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 2,
            Children =
            {
                new TextBlock { Text = row.Model.Title, Foreground = text, FontSize = WorkspaceStyle.FontSize,
                    FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                Detail(row, muted, agents)
            }
        };
        ToolTip.SetTip(label, $"{row} · PID {row.Pid}");
        line.Children.Add(label);
        if (!row.CanOpen) return line;

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsVisible = false
        };
        Add(OverviewAction.Show, "Show", "Show this terminal in a pane", muted);
        if (row.CanEnd) Add(OverviewAction.End, "End…", "End the terminal and stop its program", alert);
        Grid.SetColumn(actions, 1);
        line.Children.Add(actions);

        // The buttons take room only while the pointer or the keyboard is on the row.
        ListBoxItem? item = null;
        void Follow(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == InputElement.IsPointerOverProperty || e.Property == InputElement.IsKeyboardFocusWithinProperty)
                actions.IsVisible = item!.IsPointerOver || item.IsKeyboardFocusWithin;
        }
        line.AttachedToVisualTree += (_, _) =>
        {
            item = line.FindAncestorOfType<ListBoxItem>();
            if (item is null) return;
            item.PropertyChanged += Follow;
            actions.IsVisible = item.IsPointerOver || item.IsKeyboardFocusWithin;
        };
        line.DetachedFromVisualTree += (_, _) =>
        {
            if (item is not null) item.PropertyChanged -= Follow;
        };
        return line;

        void Add(OverviewAction action, string caption, string tip, IBrush foreground)
        {
            var button = new Button
            {
                Name = $"Overview{action}_{row.Id:N}", Content = caption, FontSize = 11, Foreground = foreground,
                Background = Brushes.Transparent
            };
            WorkspaceStyle.Compact(button);
            button.Height = 24;
            button.Padding = new Thickness(5, 0);
            AutomationProperties.SetName(button, $"{tip} · {row.Model.Title}");
            ToolTip.SetTip(button, tip);
            button.Click += async (_, e) =>
            {
                e.Handled = true;
                await invoke(row, action);
            };
            actions.Children.Add(button);
        }
    }

    // The agent state comes first: a narrow list trims the rest of the line after it.
    private static Control Detail(SessionOverviewRow row, IBrush muted, AgentStateBrushes agents)
    {
        var place = new TextBlock { Text = row.Model.Line, Foreground = muted, FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (row.Agent is null) return place;
        var badge = new AgentStateBadge(agents) { Margin = new Thickness(0, 0, 8, 0) };
        badge.Show(row.Agent, withText: true);
        DockPanel.SetDock(badge, Dock.Left);
        return new DockPanel { Children = { badge, place } };
    }
}
