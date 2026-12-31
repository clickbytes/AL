using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class WindowChromeState
{
    private bool overview;
    private bool inspector;
    private bool preferInspector;
    private WindowState previous;

    internal bool Narrow { get; private set; }
    internal bool InspectorRequested => inspector;

    internal void RequestOverview(bool visible)
    {
        overview = visible;
        preferInspector = !visible;
    }

    internal void RequestInspector(bool visible)
    {
        inspector = visible;
        preferInspector = visible;
    }

    internal void HideSides() => overview = inspector = false;

    internal (bool Overview, bool Inspector) Reflow(double width)
    {
        Narrow = width <= 760;
        return (overview && (!Narrow || !inspector || !preferInspector),
            inspector && (!Narrow || !overview || preferInspector));
    }

    internal WindowState ToggleFullScreen(WindowState current)
    {
        if (current == WindowState.FullScreen) return previous;
        previous = current;
        return WindowState.FullScreen;
    }
}
