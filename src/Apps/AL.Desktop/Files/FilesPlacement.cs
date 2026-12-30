using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>Keep the title and both lists inside the workspace, also when the window shrinks.</summary>
internal sealed class FilesPlacement
{
    private readonly Control popup;
    private readonly Control grip;
    private readonly Cursor move = new(StandardCursorType.SizeAll);
    private Vector offset;
    private (IPointer Pointer, Point Start, Vector Offset)? drag;

    internal FilesPlacement(Control popup, Control grip, Action toggleSize)
    {
        this.popup = popup;
        this.grip = grip;
        grip.PointerPressed += (_, e) =>
        {
            if (drag is not null || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed ||
                popup.Parent is not Visual owner) return;
            e.Handled = true;
            if (e.ClickCount == 2) { toggleSize(); return; }
            if (grip.Cursor != move) return;
            drag = (e.Pointer, e.GetPosition(owner), offset);
            e.Pointer.Capture(grip);
            if (e.Pointer.Captured != grip) drag = null;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (drag is not { } current || current.Pointer != e.Pointer || popup.Parent is not Visual owner) return;
            offset = current.Offset + (e.GetPosition(owner) - current.Start);
            Fit(false);
        };
        grip.PointerReleased += (_, e) =>
        {
            if (drag?.Pointer == e.Pointer) e.Pointer.Capture(null);
        };
        grip.PointerCaptureLost += (_, _) => drag = null;
    }

    internal void Fit(bool expanded)
    {
        if (popup.Parent is not Visual owner) return;
        grip.Cursor = expanded ? Cursor.Default : move;
        if (expanded) { popup.Margin = new Thickness(6); return; }
        var area = owner.Bounds.Size;
        var width = Math.Clamp(area.Width * 0.84, 700, 1160);
        var height = Math.Clamp(area.Height * 0.8, 350, 740);
        var x = Math.Max(6, Math.Round((area.Width - width) / 2));
        var y = Math.Max(6, Math.Round((area.Height - height) / 2));
        offset = new Vector(Math.Clamp(Math.Round(offset.X), 6 - x, x - 6),
            Math.Clamp(Math.Round(offset.Y), 6 - y, y - 6));
        popup.Margin = new Thickness(x + offset.X, y + offset.Y, x - offset.X, y - offset.Y);
    }
}
