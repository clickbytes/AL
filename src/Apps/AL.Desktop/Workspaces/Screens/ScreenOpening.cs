using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>What the window does for a screen that opens.</summary>
internal sealed record ScreenOpeningWindow(
    Func<SessionController> Connect, Func<WorkspacePane, Guid, Pane> Prepare, Action<WorkspacePane, Pane> Configure,
    SessionReport Said, Action<string> Refuse, Func<bool> Closing, Action ShowLaunching,
    Action<Guid, Pane> Show, Action<Guid> Focus,
    Action<Guid, Guid, SessionInfo, Guid, SessionEnd, TerminalFrame?> ShowEnd);

// A new screen starts as a split does: its terminal on a connection of its own, and its pane shown only when the
// connection of the pane has it.
internal sealed class ScreenOpening(ScreenOpeningWindow window, WindowPhases phases, SessionController link,
    WindowPaneState state, WorkspaceTabs tabs)
{
    /// <summary>Opens a screen with one pane for the terminal that the start gives, and selects it.</summary>
    /// <returns>The terminal, or null after the reason was said.</returns>
    /// <param name="installed">Runs before the new pane is drawn.</param>
    /// <param name="notStarted">Takes what the host said when no terminal was started.</param>
    internal async Task<SessionInfo?> OpenAsync(PaneStart start, Action<Pane>? installed = null,
        Action<string>? notStarted = null)
    {
        if (window.Closing() || !link.Connected) return null;
        using var opening = phases.Enter(WindowPhase.OpeningScreen, window.Refuse);
        if (opening is null) return null;
        window.ShowLaunching();
        try
        {
            // A terminal that no new screen shows keeps running, whatever started it.
            start = start with { Unplaced = PaneStart.NoScreen, ClosesUnplaced = false };
            var generation = link.Generation;
            bool Wanted() => !window.Closing() && link.Connected && link.Generation == generation;
            void Report(string message) { if (!window.Closing()) window.Refuse(message); }

            await using var launch = PaneLaunch.Alone(generation, start, window.Connect);
            // What the host said about a start that failed has reached the window as its report.
            if (await launch.PrepareAsync(Wanted, leaf => window.Prepare(leaf, generation), Report, window.Said,
                notStarted ?? (_ => { })) is not { } layout) return null;
            if (!Wanted() || launch.Install(state, layout, window.Configure) is not { } pane)
            {
                Report(start.Unplaced);
                return null;
            }
            var screen = Guid.NewGuid();
            state.Layouts.Add(screen, layout);
            tabs.AddRestoredView(screen);
            installed?.Invoke(pane);
            window.Show(screen, pane);
            // The link to the host learns of the terminal now, not with its next look at the list.
            await link.RefreshListAsync();
            if (launch.Ended is { } ended)
                window.ShowEnd(screen, pane.PaneId, ended.Session, generation, ended.End, ended.End.Frame);
            else if (!window.Closing() && state.Views.GetValueOrDefault(pane.PaneId) == pane)
            {
                await pane.Controller.ClaimIfFreeAsync();
                window.Focus(screen);
            }
            return launch.Created;
        }
        finally
        {
            opening.Dispose();
            if (!window.Closing()) window.ShowLaunching();
        }
    }
}
