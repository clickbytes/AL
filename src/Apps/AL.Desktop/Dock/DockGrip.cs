using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// Keep the starting value in the coordinate system of the window as the splitter moves.
internal sealed class DockGrip : Border
{
    private Point? start;
    private double initial;

    internal DockGrip(string name, bool vertical, IBrush border, Func<double> current, Func<double> reset, Action<double> resize)
    {
        Name = name;
        Background = Brushes.Transparent;
        Cursor = new Cursor(vertical ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
        if (vertical)
        {
            Width = 6;
            HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            Height = 7;
            Child = new Border { Background = border, VerticalAlignment = VerticalAlignment.Center, Height = 1 };
        }
        var label = vertical ? "Resize right dock" : "Resize dock groups";
        AutomationProperties.SetName(this, label);
        ToolTip.SetTip(this, label + " · Double-click to reset");
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { resize(reset()); return; }
            start = e.GetPosition(TopLevel.GetTopLevel(this));
            initial = current();
            e.Pointer.Capture(this);
        };
        PointerMoved += (_, e) =>
        {
            if (start is not { } from || e.Pointer.Captured != this) return;
            var at = e.GetPosition(TopLevel.GetTopLevel(this));
            resize(initial + (vertical ? from.X - at.X : at.Y - from.Y));
        };
        PointerReleased += (_, e) => { if (e.Pointer.Captured == this) e.Pointer.Capture(null); };
        PointerCaptureLost += (_, _) => start = null;
    }
}
