namespace AL.Desktop;

/// <summary>Stages a viewer only. A second writer or a changed source cancels the installation.</summary>
internal sealed class PaneObserver(WindowPaneState state, WindowPhases phases, SessionController host,
    INotices notices, INavigator navigator, ScreenSurface surface, Func<WorkspacePane, Guid, Pane> create,
    Action refreshPane, Action<WorkspacePane, Pane> configure)
{
    internal async Task ObserveTerminalAsync(Guid active, Guid anchor, Guid id, Guid generation)
    {
        if (phases.IsClosing || phases.IsRearranging || host.Busy || active != state.DisplayedScreen ||
            generation != host.Generation || state.ActiveLayout?.ActivePaneId != anchor ||
            !state.Layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == id))) return;
        using var phase = phases.Enter(WindowPhase.Splitting, notices.Refuse);
        if (phase is null) return;
        var leaf = new WorkspacePane(Guid.NewGuid(), id);
        Pane? staged = create(leaf, generation);
        try
        {
            await staged.ConnectAsync();
            if (phases.IsClosing || active != state.DisplayedScreen || host.Generation != generation ||
                staged.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != id ||
                state.ActiveLayout is not { } current || current.ActivePaneId != anchor ||
                !state.Layouts.Values.Any(layout => layout.Panes.Any(candidate => candidate.SessionId == id)) ||
                !current.TrySplit(anchor, leaf, Guid.NewGuid(), WorkspaceAxis.Vertical, 50, out var split))
            {
                if (!phases.IsClosing) notices.Post(staged.Refusal ?? "Cannot show the selected terminal read-only.", NoticeSeverity.Failure);
                return;
            }
            var view = staged;
            staged = null;
            view.StateChanged += refreshPane;
            state.Views.Add(leaf.PaneId, view);
            configure(leaf, view);
            surface.ShowPaneLayout(split);
            navigator.ActivatePane(leaf.PaneId);
            view.FocusTerminal();
        }
        finally
        {
            if (staged is not null) await staged.DisposeAsync();
        }
    }
}
