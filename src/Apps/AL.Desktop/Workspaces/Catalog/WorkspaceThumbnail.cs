using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class WorkspaceThumbnail(IBrush text, IBrush muted, IBrush border, IBrush accent)
{
    internal Control Window(WorkspaceWindowSnapshot window, int offset)
    {
        var views = window.Tabs.Select((tab, index) => (tab, number: offset + index + 1))
            .ToDictionary(item => item.tab.Id);
        Control Screen(WorkspaceScreenLayout tree)
        {
            if (tree is WorkspaceScreenSplit split)
                return Divide(split.Axis, split.FirstPercent, Screen(split.First), Screen(split.Second));

            var (tab, number) = views[((WorkspaceScreenLeaf)tree).ScreenId];
            var active = tab.Id == window.ActiveTabId;
            var header = WorkspaceStyle.Label(tab.DisplayName ?? $"Screen {number}", active ? accent : muted);
            header.Margin = new Thickness(6, 3);
            DockPanel.SetDock(header, Dock.Top);
            return new Border
            {
                BorderBrush = active ? accent : border, BorderThickness = new Thickness(1),
                Margin = new Thickness(2), ClipToBounds = true,
                Child = new DockPanel { Children = { header, Pane(tab.Root, tab.ActivePaneId) } }
            };
        }
        var preview = new Border
        {
            Child = window.Tabs.Length == 0 ? WorkspaceStyle.Label("No screens", muted) : Screen(window.VisibleScreens()),
            MaxWidth = 640, Height = 210, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        return preview;
    }

    private Control Pane(WorkspaceNodeSnapshot node, Guid activeId)
    {
        if (node is WorkspaceSplitSnapshot split)
            return Divide(split.Axis, split.FirstPercent, Pane(split.First, activeId), Pane(split.Second, activeId));
        var pane = (WorkspacePaneSnapshot)node;
        var label = WorkspaceStyle.Label((pane.DisplayName ?? WorkspaceStyle.ProfileLabel(pane.ProfileId)) + (pane.Session is null ? " · unbound" : ""), text);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Margin = new Thickness(2), BorderThickness = new Thickness(1), ClipToBounds = true,
            BorderBrush = node.Id == activeId ? muted : border, Child = label
        };
    }

    internal static Grid Divide(WorkspaceSplitAxis axis, int percent, Control head, Control tail)
    {
        var grid = new Grid { Children = { head, tail } };
        var first = new GridLength(percent, GridUnitType.Star);
        var second = new GridLength(100 - percent, GridUnitType.Star);
        if (axis == WorkspaceSplitAxis.Horizontal)
        {
            grid.ColumnDefinitions = new ColumnDefinitions { new(first), new(second) };
            Grid.SetColumn(tail, 1);
        }
        else
        {
            grid.RowDefinitions = new RowDefinitions { new(first), new(second) };
            Grid.SetRow(tail, 1);
        }
        return grid;
    }
}
