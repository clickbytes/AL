using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum OverviewAction { Preview, End }

internal static class OverviewTerminalRow
{
    internal static Control Build(SessionOverviewRow row, IBrush text, IBrush muted, IBrush alert,
        AgentStateBrushes agents, Func<SessionOverviewRow, OverviewAction, Task> invoke)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,24") };
        var label = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 2,
            Children =
            {
                new TextBlock { Text = row.Profile, Foreground = text, FontSize = WorkspaceStyle.FontSize,
                    FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                Detail(row, muted, agents)
            }
        };
        ToolTip.SetTip(label, row.ToString());
        line.Children.Add(label);
        if (!row.CanOpen) return line;
        Add(1, OverviewAction.Preview, WorkspaceIcon.Eye, "Preview terminal", muted);
        if (row.CanEnd)
            Add(2, OverviewAction.End, WorkspaceIcon.Stop, "End terminal…", alert);
        return line;

        void Add(int column, OverviewAction action, WorkspaceIcon icon, string caption, IBrush foreground)
        {
            var button = new Button
            {
                Name = $"Overview{action}_{row.Id:N}", Content = WorkspaceStyle.Icon(icon),
                VerticalAlignment = VerticalAlignment.Center, Foreground = foreground,
                Background = Brushes.Transparent
            };
            WorkspaceStyle.Compact(button);
            button.Width = button.Height = 24;
            button.Padding = new Thickness(0);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetName(button, $"{caption} · {row.Profile} · PID {row.Pid}");
            ToolTip.SetTip(button, caption);
            button.Click += async (_, e) =>
            {
                e.Handled = true;
                await invoke(row, action);
            };
            Grid.SetColumn(button, column);
            line.Children.Add(button);
        }
    }

    // The agent state comes first: a narrow list trims the process details after it.
    private static Control Detail(SessionOverviewRow row, IBrush muted, AgentStateBrushes agents)
    {
        var process = new TextBlock { Text = $"PID {row.Pid} · {row.Role}", Foreground = muted, FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (row.Agent is null) return process;
        var badge = new AgentStateBadge(agents) { Margin = new Thickness(0, 0, 8, 0) };
        badge.Show(row.Agent, withText: true);
        DockPanel.SetDock(badge, Dock.Left);
        return new DockPanel { Children = { badge, process } };
    }
}
