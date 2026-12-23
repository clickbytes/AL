using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Button terminalMode = ActionButton("Terminal", WorkspaceButtonVariant.Ghost);
    private readonly Button commandsMode = ActionButton("Commands", WorkspaceButtonVariant.Ghost);
    private readonly TextBlock destination = new() { TextTrimming = TextTrimming.CharacterEllipsis };

    private Border BuildInputBar()
    {
        foreach (var button in new[] { terminalMode, commandsMode, take })
        {
            WorkspaceStyle.Compact(button);
            button.Height = WorkspaceStyle.BarHeight;
            button.Padding = new Thickness(9, 0);
            button.Foreground = Text;
            button.BorderBrush = ThemeBorder;
            button.BorderThickness = new Thickness(0, 0, 1, 0);
        }
        terminalMode.Click += async (_, _) =>
        {
            if (!await tools.ReturnToTerminalAsync()) return;
            search.Dismiss(false);
            if (palette.IsVisible) palette.Dismiss();
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            RestoreWorkspaceFocus();
        };
        commandsMode.Click += (_, _) => OpenAlc();
        ToolTip.SetTip(commandsMode, "Open AL Commands");
        destination.Name = "WorkspaceInputTarget";
        destination.FontSize = WorkspaceStyle.FontSize;
        destination.Foreground = Text;
        destination.VerticalAlignment = VerticalAlignment.Center;
        destination.Margin = new Thickness(10, 0);
        destination.MaxWidth = 265;
        var modes = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { terminalMode, commandsMode, destination }
        };
        role.VerticalAlignment = status.VerticalAlignment = VerticalAlignment.Center;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.Foreground = Muted;
        status.Margin = new Thickness(6, 0);
        destination.Padding = new Thickness(2, 0);
        ToolTip.SetTip(terminalMode, "Return to the active terminal");
        ToolTip.SetTip(take, "Request input control of the selected terminal");
        role.Margin = new Thickness(8, 0);
        DockPanel.SetDock(take, Dock.Right);
        DockPanel.SetDock(role, Dock.Right);
        var waiting = BuildWaitingAgents();
        DockPanel.SetDock(waiting, Dock.Right);
        DockPanel.SetDock(modes, Dock.Left);
        return new Border
        {
            Name = "WorkspaceStatusBar", Background = Surface, BorderBrush = ThemeBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new DockPanel
            {
                Height = WorkspaceStyle.BarHeight, Children = { take, role, waiting, modes, status }
            }
        };
    }

    private void ShowInputDestination(string mode)
    {
        commandsMode.Background = alcPanel.IsVisible ? ThemeSelected : Brushes.Transparent;
        terminalMode.Background = mode == "Terminal" ? ThemeSelected : Brushes.Transparent;
        destination.Text = mode switch
        {
            "Terminal" when ActiveController.Current is { } session =>
                $"Keys go to {ActivePaneDisplayName() ?? ShellName(session.Shell)} · {session.ProcessId}",
            "Commands" => "Keys go to AL Commands",
            "No session" => "No terminal selected",
            _ => mode
        };
    }

    private string? ActivePaneDisplayName() => ActiveLayout is { } layout
        ? activePaneDisplayNames.GetValueOrDefault(layout.ActivePaneId)
        : null;
}
