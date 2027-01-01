using AL.Commands;

namespace AL.Desktop;

internal sealed class CommandContextFactory(
    CommandScope scope, IPanes panes, WorkspaceToolHost tools, IActivePane active, SessionController host,
    LaunchDefaults defaults, WorkspaceContext workspace, PaletteLabels labels, WorkspaceActions actions)
{
    internal CommandContext Create()
    {
        var view = scope.View;
        var target = scope.Capture(view);
        bool Current() => scope.Available && scope.Blocker(target) is null;
        var screen = panes.DisplayedScreen;
        var layout = panes.ActiveLayout;
        var screenLabel = screen is Guid shown ? labels.Screen(shown) : "";
        var terminal = active.Controller.Current;
        var generation = host.Generation;
        return new()
        {
            State = new(screen is not null && layout is not null, tools.IsVisible, !host.Connected,
                host.Busy),
            View = view, Screen = screen, Layout = layout, Terminal = terminal, Writer = target.Writer,
            SessionId = workspace.Id,
            SessionLabel = labels.Session(),
            ScreenLabel = screenLabel,
            PaneLabel = screen is Guid of && layout is not null
                ? $"{screenLabel} / {labels.Pane(of, layout.ActivePaneId)}" : "",
            TerminalLabel = terminal is null ? "" : $"{WorkspaceStyle.ProfileLabel(terminal.Shell)} · PID {terminal.ProcessId}",
            PreferredShell = defaults.ShellFrom(host.Shells),
            Host = new(host),
            Selection = new(view, Current, actions.RunAsync),
            Current = Current,
            TargetBlocker = () => scope.Blocker(target),
            // What is shown when the palette opens is what a command of the screen acts on.
            SameScreen = () => !tools.IsVisible && panes.ActiveLayout == layout && Current(),
            SameHost = () => host.Connected && host.Generation == generation
        };
    }
}
