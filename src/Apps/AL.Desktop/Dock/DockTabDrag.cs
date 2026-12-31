using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// One capture owner for both tab rows. A drag outside either header cancels without changing groups.
internal sealed class DockTabDrag
{
    private readonly Grid host;
    private readonly StackPanel first, second;
    private readonly Action<WorkspaceDockView, bool, int> move;
    private readonly Border marker;
    private (WorkspaceDockView Tab, Point Origin)? pressed;
    private bool dragging;

    internal DockTabDrag(Grid host, StackPanel first, StackPanel second, IBrush accent,
        Action<WorkspaceDockView, bool, int> move)
    {
        (this.host, this.first, this.second, this.move) = (host, first, second, move);
        marker = new Border
        {
            Width = 2, Background = accent, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, IsVisible = false, IsHitTestVisible = false
        };
        host.Children.Add(marker);
        host.AddHandler(InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        host.AddHandler(InputElement.PointerMovedEvent, Drag, RoutingStrategies.Tunnel, handledEventsToo: true);
        host.AddHandler(InputElement.PointerReleasedEvent, Drop, RoutingStrategies.Tunnel, handledEventsToo: true);
        host.PointerCaptureLost += (_, e) => { if (e.Source == host) End(); };
    }

    private StackPanel? Row(PointerEventArgs e)
    {
        if (new Rect(first.Bounds.Size).Contains(e.GetPosition(first))) return first;
        return second.IsEffectivelyVisible && new Rect(second.Bounds.Size).Contains(e.GetPosition(second)) ? second : null;
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        End();
        if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed || Row(e) is not { } row) return;
        var point = e.GetPosition(row);
        if (row.Children.FirstOrDefault(c => c.Bounds.Contains(point))?.Tag is WorkspaceDockView tab)
            pressed = (tab, e.GetPosition(host));
    }

    private (int Index, double Edge) Position(StackPanel row, WorkspaceDockView tab, PointerEventArgs e)
    {
        var others = row.Children.Where(c => !Equals(c.Tag, tab)).ToArray();
        int index = others.Count(c => c.Bounds.Center.X < e.GetPosition(row).X);
        return (index, index < others.Length ? others[index].Bounds.Left : others.LastOrDefault()?.Bounds.Right ?? 0);
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (pressed is not { } start) return;
        if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed) { End(); return; }
        var delta = e.GetPosition(host) - start.Origin;
        if (!dragging && Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) < 6) return;
        dragging = true;
        if (e.Pointer.Captured != host) e.Pointer.Capture(host);
        e.Handled = true;
        marker.IsVisible = false;
        if (Row(e) is not { } row || row.TranslatePoint(default, host) is not { } at) return;
        var (_, edge) = Position(row, start.Tab, e);
        marker.Margin = new Thickness(at.X + edge - 1, at.Y, 0, 0);
        marker.Height = row.Bounds.Height;
        marker.IsVisible = true;
    }

    private void Drop(object? sender, PointerReleasedEventArgs e)
    {
        if (!dragging || pressed is not { } start) { End(); return; }
        var target = Row(e);
        End();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (target is not null) move(start.Tab, target == second, Position(target, start.Tab, e).Index);
    }

    private void End()
    {
        pressed = null;
        dragging = false;
        marker.IsVisible = false;
    }
}
