namespace AL.Desktop;

/// <summary>Where a pane moves to: a screen of its window, a new screen or a new window.</summary>
internal sealed record PaneDestination(Guid? Screen, bool InNewWindow)
{
    internal static PaneDestination NewScreen { get; } = new(null, InNewWindow: false);
    internal static PaneDestination NewWindow { get; } = new(null, InNewWindow: true);
}

/// <summary>One pane of a window, wherever its terminal lives.</summary>
internal interface IPaneHandle
{
    Guid PaneId { get; }
    SessionController Controller { get; }
    TerminalView Terminal { get; }

    /// <summary>Selects the pane. False when the window can no longer act on it.</summary>
    bool Activate();

    Task MoveAsync(PaneDestination destination);
    Task CloseAsync();
    Task MoveToBackgroundAsync();
    Task EndAsync();
}

internal sealed partial class TerminalWindow
{
    private sealed class ShownPane(TerminalWindow window, Pane view) : IPaneHandle
    {
        public Guid PaneId => view.PaneId;
        public SessionController Controller => view.Controller;
        public TerminalView Terminal => view.Terminal;

        public bool Activate()
        {
            if (!window.ActivatePane(view.Header, () => view.PaneId)) return false;
            Terminal.Focus();
            return true;
        }

        public Task MoveAsync(PaneDestination destination) => destination.InNewWindow
            ? window.MovePaneToNewWindowAsync(view) : window.MovePaneToScreenAsync(view.PaneId, destination.Screen);
        public Task CloseAsync() => window.CloseActivePaneAsync();
        public Task MoveToBackgroundAsync() => window.MoveActivePaneToBackgroundAsync();
        public Task EndAsync() => window.EndActiveTerminalAsync();
    }

    private IPaneHandle? ActivePaneHandle() => ActivePane is { } view ? new ShownPane(this, view) : null;
}
