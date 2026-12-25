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

    /// <summary>Whether the pane can also move to a screen that already exists.</summary>
    bool MovesToScreens { get; }

    /// <summary>Selects the pane. False when the window can no longer act on it.</summary>
    bool Activate();

    Task MoveAsync(PaneDestination destination);
    Task CloseAsync();
    Task MoveToBackgroundAsync();
    Task EndAsync();
}

// The first pane of a window is the window's own terminal. Only these two classes know the difference.
internal sealed partial class TerminalWindow
{
    private abstract class ShownPane(TerminalWindow window, PaneHeader header, Func<Guid?> id) : IPaneHandle
    {
        protected TerminalWindow Host => window;
        public Guid PaneId => id() ?? Guid.Empty;
        public abstract SessionController Controller { get; }
        public abstract TerminalView Terminal { get; }
        public abstract bool MovesToScreens { get; }

        public bool Activate()
        {
            if (!window.ActivatePane(header, id)) return false;
            Terminal.Focus();
            return true;
        }

        public abstract Task MoveAsync(PaneDestination destination);
        public Task CloseAsync() => window.CloseActivePaneAsync();
        public Task MoveToBackgroundAsync() => window.MoveActivePaneToBackgroundAsync();
        public Task EndAsync() => window.EndActiveTerminalAsync();
    }

    private sealed class FirstPane(TerminalWindow window)
        : ShownPane(window, window.primaryPaneHeader, () => window.PrimaryViewId)
    {
        public override SessionController Controller => Host.controller;
        public override TerminalView Terminal => Host.terminal;
        // Its terminal is the window's own, which cannot join the panes of another screen.
        public override bool MovesToScreens => false;

        public override Task MoveAsync(PaneDestination destination) => destination.Screen is null
            ? Host.MovePrimaryPaneAsync(destination.InNewWindow) : Task.CompletedTask;
    }

    private sealed class SplitPane(TerminalWindow window, Guid paneId, WorkspacePaneView view)
        : ShownPane(window, view.Header, () => paneId)
    {
        public override SessionController Controller => view.Controller;
        public override TerminalView Terminal => view.Terminal;
        public override bool MovesToScreens => true;

        public override Task MoveAsync(PaneDestination destination)
        {
            if (destination.Screen is Guid screen) return Host.MovePaneToScreenAsync(PaneId, screen);
            return Host.ActiveLayout?.Panes.FirstOrDefault(leaf => leaf.PaneId == PaneId) is { } leaf
                ? Host.MovePaneAsync(leaf, destination.InNewWindow) : Task.CompletedTask;
        }
    }

    private IPaneHandle? ActivePaneHandle() => ActiveLayout is not { } layout ? null
        : ActivePane is { } view ? new SplitPane(this, layout.ActivePaneId, view) : new FirstPane(this);
}
