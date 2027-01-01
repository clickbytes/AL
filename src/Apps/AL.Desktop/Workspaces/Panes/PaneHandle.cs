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

internal sealed record PaneHandleActions(Func<Pane, bool> Activate, Func<Pane, Task> ToWindow,
    Func<Guid, Guid?, Task> ToScreen, Func<Task> Close, Func<Task> Background, Func<Task> End);

internal sealed class ShownPane(PaneHandleActions actions, Pane view) : IPaneHandle
{
    public Guid PaneId => view.PaneId;
    public SessionController Controller => view.Controller;
    public TerminalView Terminal => view.Terminal;

    public bool Activate()
    {
        if (!actions.Activate(view)) return false;
        Terminal.Focus();
        return true;
    }

    public Task MoveAsync(PaneDestination destination) => destination.InNewWindow
        ? actions.ToWindow(view) : actions.ToScreen(view.PaneId, destination.Screen);
    public Task CloseAsync() => actions.Close();
    public Task MoveToBackgroundAsync() => actions.Background();
    public Task EndAsync() => actions.End();
}
