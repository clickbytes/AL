using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>
/// Scrolling of a row of tabs that has no scroll bar: the mouse wheel moves it, and the active tab stays in
/// view when the row changes size.
/// </summary>
internal sealed class TabScrolling
{
    private const double WheelStep = 50;
    private readonly ScrollViewer viewer;
    private Control? active;

    internal TabScrolling(ScrollViewer viewer)
    {
        this.viewer = viewer;
        // Before the content presenter, which gives a vertical wheel no meaning in a horizontal row.
        viewer.AddHandler(InputElement.PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        viewer.SizeChanged += (_, _) => Reveal();
    }

    internal void Keep(Control? tab)
    {
        active = tab;
        Reveal();
    }

    // After the layout pass, when the tab has its place.
    private void Reveal()
    {
        if (active is not { } tab) return;
        Dispatcher.UIThread.Post(() => { if (tab == active) tab.BringIntoView(); }, DispatcherPriority.Loaded);
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        var hidden = viewer.Extent.Width - viewer.Viewport.Width;
        // A horizontal wheel and Shift+wheel already scroll.
        if (e.Delta.X != 0 || e.Delta.Y == 0 || e.KeyModifiers != KeyModifiers.None || hidden <= 0) return;
        viewer.Offset = viewer.Offset.WithX(Math.Clamp(viewer.Offset.X - e.Delta.Y * WheelStep, 0, hidden));
        e.Handled = true;
    }
}
