using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// Dragging a tab along its row. The tabs carry their ids as tags. A marker shows where the tab would drop, and a
/// pointer that moved less than the threshold stays a click.
/// </summary>
internal sealed class TabReorder
{
    private const double Threshold = 6;
    private readonly Panel row;
    private readonly IBrush color;
    private readonly Action<Guid, int> moved;
    private (Guid Tab, Point From)? pressed;
    private bool dragging;
    private Border? marker;

    internal TabReorder(Panel row, IBrush color, Action<Guid, int> moved)
    {
        this.row = row;
        this.color = color;
        this.moved = moved;
        row.AddHandler(InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        row.AddHandler(InputElement.PointerMovedEvent, Drag, RoutingStrategies.Tunnel, handledEventsToo: true);
        row.AddHandler(InputElement.PointerReleasedEvent, Drop, RoutingStrategies.Tunnel, handledEventsToo: true);
        row.PointerCaptureLost += (_, _) => End();
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        End();
        if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
        var at = e.GetPosition(row);
        if (row.Children.FirstOrDefault(tab => tab.Bounds.Contains(at))?.Tag is Guid id) pressed = (id, at);
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (pressed is not { } start) return;
        if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
        {
            End();
            return;
        }
        var x = e.GetPosition(row).X;
        if (!dragging && Math.Abs(x - start.From.X) < Threshold) return;
        dragging = true;
        // Takes the pointer from the tab button, so that the release is no click.
        if (!ReferenceEquals(e.Pointer.Captured, row)) e.Pointer.Capture(row);
        Mark(start.Tab, x);
        e.Handled = true;
    }

    private void Drop(object? sender, PointerReleasedEventArgs e)
    {
        if (pressed is not { } start) return;
        var drop = dragging;
        var index = Index(start.Tab, e.GetPosition(row).X);
        End();
        if (!drop) return;
        e.Pointer.Capture(null);
        e.Handled = true;
        moved(start.Tab, index);
    }

    private Control[] Others(Guid dragged) => row.Children.Where(tab => !Equals(tab.Tag, dragged)).ToArray();

    // The place among the other tabs: after every one whose middle is left of the pointer.
    private int Index(Guid dragged, double x) => Others(dragged).Count(tab => tab.Bounds.Center.X < x);

    private void Mark(Guid dragged, double x)
    {
        if (AdornerLayer.GetAdornerLayer(row) is not { } layer) return;
        var others = Others(dragged);
        if (others.Length == 0) return;
        var index = Index(dragged, x);
        var edge = index < others.Length ? others[index].Bounds.Left : others[^1].Bounds.Right;
        if (marker is null)
        {
            marker = new Border
            {
                Name = "TabDropMarker", Width = 2, Background = color, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            AdornerLayer.SetAdornedElement(marker, row);
            layer.Children.Add(marker);
        }
        marker.Margin = new Thickness(Math.Max(0, edge - 1), 0, 0, 0);
    }

    private void End()
    {
        // Cleared first: giving up the capture reports its loss.
        pressed = null;
        dragging = false;
        if (marker is null) return;
        (marker.Parent as Panel)?.Children.Remove(marker);
        marker = null;
    }
}
