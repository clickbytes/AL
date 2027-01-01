using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class WorkspaceLayoutView(Func<WorkspacePane, Control> createPane, Action<Guid, int> commitRatio) : Border
{
    private const int SplitterSize = 5;
    private readonly Dictionary<WorkspacePane, Control> panes = [];
    private readonly Dictionary<Guid, SplitVisual> splits = [];
    private WorkspaceNode? displayedRoot;

    public void ClearLayout()
    {
        Child = null;
        foreach (var branch in splits.Values) branch.Grid.Children.Clear();
        splits.Clear();
        panes.Clear();
        displayedRoot = null;
    }

    public void ShowLayout(WorkspaceLayout layout)
    {
        var root = layout.Root;
        // A pane without a terminal equals the one it replaces, so only its control tells that it has a new view.
        var replaced = layout.Panes.Where(pane => panes.TryGetValue(pane, out var shown) && shown != createPane(pane))
            .ToArray();
        if (replaced.Length == 0 && Equals(displayedRoot, root)) return;
        if (replaced.Length == 0 && SameStructure(displayedRoot, root))
        {
            RefreshRatios(root);
        }
        else
        {
            var focus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
            Child = null;
            foreach (var branch in splits.Values) branch.Grid.Children.Clear();
            splits.Clear();
            var retained = layout.Panes.ToHashSet();
            foreach (var removed in panes.Keys.Where(pane => !retained.Contains(pane)).Concat(replaced).ToArray())
                panes.Remove(removed);
            Child = Build(root);
            displayedRoot = root;
            if (focus is not null && this.IsVisualAncestorOf(focus)) focus.Focus();
        }
        displayedRoot = root;
    }

    private static bool SameStructure(WorkspaceNode? before, WorkspaceNode after) => (before, after) switch
    {
        (WorkspacePane oldPane, WorkspacePane newPane) => oldPane == newPane,
        (WorkspaceSplit oldSplit, WorkspaceSplit newSplit) =>
            oldSplit.SplitId == newSplit.SplitId && oldSplit.Axis == newSplit.Axis &&
            SameStructure(oldSplit.First, newSplit.First) && SameStructure(oldSplit.Second, newSplit.Second),
        _ => false
    };

    private void RefreshRatios(WorkspaceNode node)
    {
        if (node is not WorkspaceSplit split) return;
        splits[split.SplitId].SetRatio(split.FirstPercent);
        RefreshRatios(split.First);
        RefreshRatios(split.Second);
    }

    private Control Build(WorkspaceNode node)
    {
        if (node is WorkspacePane pane)
        {
            if (!panes.TryGetValue(pane, out var control))
                panes.Add(pane, control = createPane(pane));
            Grid.SetRow(control, 0);
            Grid.SetColumn(control, 0);
            return control;
        }

        var split = (WorkspaceSplit)node;
        var horizontal = split.Axis == WorkspaceAxis.Horizontal;
        var branch = new SplitVisual(horizontal, split.FirstPercent);
        splits.Add(split.SplitId, branch);
        var first = Build(split.First);
        var second = Build(split.Second);
        var splitter = new GridSplitter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Focusable = true,
            ResizeDirection = horizontal ? GridResizeDirection.Columns : GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext
        };
        AutomationProperties.SetName(splitter, horizontal ? "Resize columns" : "Resize rows");
        if (horizontal)
        {
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(second, 2);
        }
        else
        {
            Grid.SetRow(splitter, 1);
            Grid.SetRow(second, 2);
        }
        branch.Grid.Children.Add(first);
        branch.Grid.Children.Add(splitter);
        branch.Grid.Children.Add(second);
        splitter.AddHandler(GridSplitter.DragCompletedEvent, (_, _) => QueueCommit(split.SplitId, branch),
            RoutingStrategies.Bubble, handledEventsToo: true);
        splitter.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (horizontal ? e.Key is Key.Left or Key.Right : e.Key is Key.Up or Key.Down)
                QueueCommit(split.SplitId, branch);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        return branch.Grid;
    }

    private void QueueCommit(Guid id, SplitVisual branch) => Dispatcher.UIThread.Post(() =>
    {
        if (!splits.TryGetValue(id, out var current) || current != branch) return;
        var old = branch.Percent;
        var next = branch.GetMeasuredPercent();
        branch.SetRatio(next);
        if (next != old) commitRatio(id, next);
    }, DispatcherPriority.Input);

    private sealed class SplitVisual
    {
        private readonly bool horizontal;
        public Grid Grid { get; } = new();
        public int Percent { get; private set; }

        public SplitVisual(bool horizontal, int percent)
        {
            this.horizontal = horizontal;
            var divider = new GridLength(SplitterSize);
            if (horizontal)
                Grid.ColumnDefinitions = new ColumnDefinitions
                {
                    new(), new() { Width = divider }, new()
                };
            else
                Grid.RowDefinitions = new RowDefinitions
                {
                    new(), new() { Height = divider }, new()
                };
            SetRatio(percent);
        }

        public void SetRatio(int percent)
        {
            Percent = percent;
            var first = new GridLength(percent, GridUnitType.Star);
            var second = new GridLength(100 - percent, GridUnitType.Star);
            if (horizontal)
            {
                Grid.ColumnDefinitions[0].Width = first;
                Grid.ColumnDefinitions[2].Width = second;
            }
            else
            {
                Grid.RowDefinitions[0].Height = first;
                Grid.RowDefinitions[2].Height = second;
            }
        }

        public int GetMeasuredPercent()
        {
            // With two star definitions, GridSplitter stores its resized lengths as star weights.
            var first = horizontal ? Grid.ColumnDefinitions[0].Width.Value : Grid.RowDefinitions[0].Height.Value;
            var second = horizontal ? Grid.ColumnDefinitions[2].Width.Value : Grid.RowDefinitions[2].Height.Value;
            return first + second > 0
                ? (int)Math.Clamp(Math.Round(100 * first / (first + second)), WorkspaceLayout.MinimumRatio, WorkspaceLayout.MaximumRatio)
                : Percent;
        }
    }
}
