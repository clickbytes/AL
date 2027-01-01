using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class ScreenLayoutView(Func<Guid, Control> resolveScreen, Action<WorkspaceScreenLayout> changed) : Border
{
    private readonly Dictionary<string, SplitVisual> splits = [];
    private WorkspaceScreenLayout? displayed;

    public void ClearLayout()
    {
        Child = null;
        foreach (var split in splits.Values) split.Grid.Children.Clear();
        splits.Clear();
        displayed = null;
    }

    public void ShowLayout(WorkspaceScreenLayout tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (Equals(displayed, tree)) return;
        if (SameStructure(displayed, tree)) RefreshRatios(tree, "");
        else
        {
            var focus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
            bool hadFocus = focus is not null && focus.GetVisualAncestors().Any(ancestor => ReferenceEquals(ancestor, this));
            Child = null;
            foreach (var split in splits.Values) split.Grid.Children.Clear();
            splits.Clear();
            Child = Build(tree, "");
            displayed = tree;
            if (hadFocus) focus!.Focus();
        }
        displayed = tree;
    }

    private static bool SameStructure(WorkspaceScreenLayout? a, WorkspaceScreenLayout b) => (a, b) switch
    {
        (WorkspaceScreenLeaf x, WorkspaceScreenLeaf y) => x.ScreenId == y.ScreenId,
        (WorkspaceScreenSplit x, WorkspaceScreenSplit y) => x.Axis == y.Axis &&
            SameStructure(x.First, y.First) && SameStructure(x.Second, y.Second),
        _ => false
    };

    private void RefreshRatios(WorkspaceScreenLayout node, string path)
    {
        if (node is not WorkspaceScreenSplit split) return;
        if (splits.TryGetValue(path, out var visual)) visual.SetRatio(split.FirstPercent);
        RefreshRatios(split.First, path + "0");
        RefreshRatios(split.Second, path + "1");
    }

    private Control Build(WorkspaceScreenLayout node, string path)
    {
        if (node is WorkspaceScreenLeaf leaf) return resolveScreen(leaf.ScreenId);
        var split = (WorkspaceScreenSplit)node;
        var id = path;
        var horizontal = split.Axis == WorkspaceSplitAxis.Horizontal;
        var visual = new SplitVisual(id, horizontal, split.FirstPercent);
        splits[id] = visual;
        var first = Build(split.First, path + "0");
        var second = Build(split.Second, path + "1");
        Grid.SetRow(first, 0); Grid.SetColumn(first, 0);
        Grid.SetRow(second, 0); Grid.SetColumn(second, 0);
        var line = new Border
        {
            Width = horizontal ? 1 : double.NaN, Height = horizontal ? double.NaN : 1,
            Background = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        var splitter = new GridSplitter
        {
            Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch, Focusable = true, MinWidth = 12, MinHeight = 12,
            ResizeDirection = horizontal ? GridResizeDirection.Columns : GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext
        };
        AutomationProperties.SetName(splitter, horizontal ? "Resize screens horizontally" : "Resize screens vertically");
        if (horizontal)
        {
            Grid.SetColumn(line, 1); Grid.SetRow(line, 0);
            Grid.SetColumn(splitter, 1); Grid.SetRow(splitter, 0);
            Grid.SetColumn(second, 2);
        }
        else
        {
            Grid.SetRow(line, 1); Grid.SetColumn(line, 0);
            Grid.SetRow(splitter, 1); Grid.SetColumn(splitter, 0);
            Grid.SetRow(second, 2);
        }
        visual.Grid.Children.Add(first); visual.Grid.Children.Add(line); visual.Grid.Children.Add(splitter); visual.Grid.Children.Add(second);
        splitter.AddHandler(GridSplitter.DragCompletedEvent, (_, _) => QueueCommit(id, visual), RoutingStrategies.Bubble, true);
        splitter.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (horizontal ? e.Key is Key.Left or Key.Right : e.Key is Key.Up or Key.Down) QueueCommit(id, visual);
        }, RoutingStrategies.Bubble, true);
        return visual.Grid;
    }

    private void QueueCommit(string id, SplitVisual split) => Dispatcher.UIThread.Post(() =>
    {
        if (!splits.TryGetValue(id, out var current) || current != split) return;
        int old = split.Percent;
        int next = split.GetMeasuredPercent();
        split.SetRatio(next);
        if (next != old && displayed is { } tree)
        {
            var updated = UpdateRatio(tree, id, "", next);
            displayed = updated;
            changed(updated);
        }
    }, DispatcherPriority.Input);

    private static WorkspaceScreenLayout UpdateRatio(WorkspaceScreenLayout node, string target, string path, int ratio) => node switch
    {
        WorkspaceScreenSplit split when path == target => split with { FirstPercent = ratio },
        WorkspaceScreenSplit split => split with { First = UpdateRatio(split.First, target, path + "0", ratio),
            Second = UpdateRatio(split.Second, target, path + "1", ratio) },
        _ => node
    };

    private sealed class SplitVisual
    {
        private readonly bool horizontal;
        private int percent;
        internal Grid Grid { get; } = new();
        internal SplitVisual(string id, bool horizontal, int ratio)
        {
            Id = id; this.horizontal = horizontal;
            if (horizontal) Grid.ColumnDefinitions = new ColumnDefinitions("*,7,*");
            else Grid.RowDefinitions = new RowDefinitions("*,7,*");
            SetRatio(ratio);
        }
        internal string Id { get; }
        internal int Percent => percent;
        internal void SetRatio(int ratio)
        {
            percent = ratio;
            var first = new GridLength(ratio, GridUnitType.Star);
            var second = new GridLength(100 - ratio, GridUnitType.Star);
            if (horizontal) { Grid.ColumnDefinitions[0].Width = first; Grid.ColumnDefinitions[2].Width = second; }
            else { Grid.RowDefinitions[0].Height = first; Grid.RowDefinitions[2].Height = second; }
        }
        internal int GetMeasuredPercent()
        {
            double first = horizontal ? Grid.ColumnDefinitions[0].Width.Value : Grid.RowDefinitions[0].Height.Value;
            double second = horizontal ? Grid.ColumnDefinitions[2].Width.Value : Grid.RowDefinitions[2].Height.Value;
            return first + second > 0 ? (int)Math.Clamp(Math.Round(100 * first / (first + second)), 10, 90) : percent;
        }
    }
}
