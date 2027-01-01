using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>A screen shows the view that a pane has now, also when the pane itself did not change.</summary>
internal static class LayoutViewChecks
{
    internal static void Run()
    {
        // Without a terminal both records of the pane are equal: the one before and the one after a failed start.
        var left = new WorkspacePane(Guid.NewGuid(), null);
        var right = new WorkspacePane(Guid.NewGuid(), null);
        if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, left, right),
                left.PaneId, out var layout))
            throw new InvalidOperationException("The layout is refused.");
        var views = new Dictionary<Guid, Control> { [left.PaneId] = new Border(), [right.PaneId] = new Border() };
        var screen = new WorkspaceLayoutView(pane => views[pane.PaneId], (_, _) => { });
        var window = new Window { Width = 600, Height = 300, Content = screen };
        window.Show();
        try
        {
            screen.ShowLayout(layout);
            Dispatcher.UIThread.RunJobs();
            var kept = views[left.PaneId];
            var replaced = views[right.PaneId];
            views[right.PaneId] = new Border();
            screen.ShowLayout(layout);
            Dispatcher.UIThread.RunJobs();
            Require(views[right.PaneId].IsAttachedToVisualTree() && !replaced.IsAttachedToVisualTree(),
                "The screen keeps the old view of a pane.");
            Require(kept.IsAttachedToVisualTree(), "The other pane lost its view.");
            var shown = screen.Child;
            screen.ShowLayout(layout);
            Require(ReferenceEquals(shown, screen.Child), "An unchanged screen was built again.");
        }
        finally { window.Close(); }
        Console.WriteLine("PASS a screen shows the new view of a pane whose start failed");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
