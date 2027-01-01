using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The pane to split and everything around it that must stay the same until the new pane is shown.</summary>
internal sealed record PaneSplitTarget(Guid Screen, WorkspaceLayout Layout, WorkspaceAxis Axis, Guid Generation,
    long Revision, string? Domain);

internal sealed record PaneCreation(Func<SessionController> Connect, Func<WorkspacePane, Guid, Pane> Prepare,
    Action<WorkspacePane, Pane> Configure, SessionReport Said, Action Refresh,
    Action<Guid, Guid, SessionInfo, Guid, SessionEnd?, TerminalFrame?> ShowEnd);

/// <summary>Captures a split request and only publishes the staged pane if the same target is still selected.</summary>
internal sealed class PaneSplits(WindowPaneState state, WindowNavigationState navigation, SessionController host,
    WindowPhases phases, IActivePane active, INavigator navigator, LaunchDefaults defaults, Func<ShellStarter> shells,
    IActivity activitySource, IDialogs dialogs, INotices notices, Func<IBrush> accent, PaneCreation create,
    ScreenSurface surface)
{
    // Null when no screen is shown or it has no room.
    internal PaneSplitTarget? CaptureSplit(WorkspaceAxis axis) =>
        state.DisplayedScreen is Guid screen && state.ActiveLayout is { Panes.Count: < WorkspaceLayout.MaximumPanes } layout
            ? new(screen, layout, axis, host.Generation, navigation.Revision, defaults.Domain) : null;

    private bool IsCurrent(PaneSplitTarget target) => !phases.IsClosing && host.Connected &&
        host.Generation == target.Generation && state.DisplayedScreen == target.Screen &&
        navigation.Revision == target.Revision && state.ActiveLayout == target.Layout && defaults.Domain == target.Domain;

    internal async Task SplitWorkspaceAsync(WorkspaceAxis axis)
    {
        if (phases.IsClosing || phases.IsChangingLayout || !host.Connected ||
            state.DisplayedScreen is null || state.ActiveLayout is null) return;
        var shell = defaults.ShellFrom(host.Shells);
        if (CaptureSplit(axis) is not { } target || shell is null || !ShellSelection.CanStart(shell, host.Shells))
        {
            notices.Post("Choose an available shell and leave room for a new pane.", NoticeSeverity.Warning);
            return;
        }
        await SplitAsync(target, PaneStart.Shell(shell, target.Domain, shells()), notices.Refuse);
    }

    /// <summary>Starts a terminal beside the captured pane and selects it. Null after the reason was said.</summary>
    /// <param name="installed">Runs before the new pane is drawn.</param>
    internal async Task<Pane?> SplitAsync(PaneSplitTarget target, PaneStart start, Action<string> say,
        Action<Pane>? installed = null)
    {
        void Report(string message) { if (!phases.IsClosing) say(message); }

        if (phases.IsChangingLayout || !IsCurrent(target))
        {
            Report("The screen changed. Nothing was started.");
            return null;
        }
        using var phase = phases.Enter(WindowPhase.Splitting, Report);
        if (phase is null) return null;
        using var activity = activitySource.Begin("Opening pane…");
        await using var operation = PaneLaunch.Beside(target.Layout, target.Axis, target.Generation, start, create.Connect);
        WorkspaceLayout? next;
        using (new PaneSplitPreview(active.Terminal, target.Axis, accent(),
            () => IsCurrent(target) && !dialogs.IsOpen))
            next = await operation.PrepareAsync(() => IsCurrent(target),
                leaf => create.Prepare(leaf, target.Generation), Report, create.Said);
        if (next is null) return null;
        if (!IsCurrent(target) || operation.Install(state, next, create.Configure) is not { } pane)
        {
            Report(start.Unplaced);
            return null;
        }
        pane.StateChanged += create.Refresh;
        installed?.Invoke(pane);
        surface.ShowPaneLayout(next);
        if (operation.Ended is { } ended)
        {
            create.ShowEnd(target.Screen, pane.PaneId, ended.Session, target.Generation, ended.End, ended.End.Frame);
            return pane;
        }
        // Rebuilding the visual tree can restore focus to the old terminal,
        // activating its pane again through GotFocus. Select the split once.
        if (state.DisplayedScreen != target.Screen || state.Views.GetValueOrDefault(pane.PaneId) != pane) return pane;
        navigator.ActivatePane(pane.PaneId);
        await pane.Controller.ClaimIfFreeAsync();
        if (!phases.IsClosing) navigator.LeavePage();
        if (!phases.IsClosing && state.DisplayedScreen == target.Screen && state.ActivePane == pane) pane.FocusTerminal();
        return pane;
    }
}
