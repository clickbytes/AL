using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>
/// The panels beside the panes: the Explorer on the left and the right dock. It holds which of them the person wants.
/// The body of the window gives them their place and hides one when the window is too narrow for both.
/// </summary>
internal sealed class SidePanels
{
    private bool explorer;
    private bool dock;
    private bool prefersDock;

    internal Border Explorer { get; } = new() { Name = "WorkspaceSidebar", IsVisible = false };
    internal Border Dock { get; } = new() { Name = "InspectorDock", IsVisible = false };

    /// <summary>Whether the window has room for one panel only, and that lies over the panes.</summary>
    internal bool Narrow { get; private set; }

    /// <summary>Whether the person wants the dock, also while a tool page hides it.</summary>
    internal bool DockWanted => dock;

    /// <summary>A panel needs another place or size.</summary>
    internal event Action? Moved;

    internal void WantExplorer(bool visible)
    {
        explorer = visible;
        prefersDock = !visible;
    }

    internal void WantDock(bool visible)
    {
        dock = visible;
        prefersDock = visible;
    }

    /// <summary>Places the panels again after a change of what they show.</summary>
    internal void Arrange() => Moved?.Invoke();

    /// <summary>Which panels fit. The one asked for last stays when there is room for one.</summary>
    internal (bool Explorer, bool Dock) Fit(double width)
    {
        Narrow = width <= 760;
        return (explorer && (!Narrow || !dock || !prefersDock), dock && (!Narrow || !explorer || prefersDock));
    }
}
