namespace AL.Desktop;

// A target records both the active connection and the navigation revision at capture time.
internal sealed class CommandScope(
    IActivePane active, IPanes panes, WindowNavigationState navigation, Func<bool> dialogOpen,
    WindowPhases phases, SessionController host)
{
    internal Guid? View => panes.ActiveLayout?.ActivePaneId;
    internal bool Closing => phases.IsClosing;
    internal bool Available => !Closing && !dialogOpen();

    internal string? LaunchBlocker => !host.Connected ? "Connect to the session host first."
        : phases.IsOpeningScreen || host.Busy ? "Wait for the current host operation to finish."
        : host.Shells.Count == 0 ? "No shell is available on this host."
        : null;

    internal CommandTarget Capture(Guid? view) => new(active.Controller, view, navigation.Revision);

    internal string? Blocker(CommandTarget target) =>
        target.Blocker(active.Controller, View, navigation.Revision, Closing);

    internal Func<bool> CapturePaletteTarget(Guid? view)
    {
        var target = Capture(view);
        return () => Available && Blocker(target) is null;
    }
}
