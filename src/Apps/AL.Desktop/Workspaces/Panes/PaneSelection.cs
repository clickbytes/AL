namespace AL.Desktop;

/// <summary>Changes to the active pane, including zoom, keep keyboard focus on the selected view.</summary>
internal sealed class PaneSelection(WindowPaneState state, ScreenLayoutState screens, PaneZoomState zoom,
    ScreenSurface surface, WindowNavigationState navigation, IWindowLife life, ILayoutSaver save,
    IRedraw redraw, IActivePane active, Action dismissSearch)
{
    internal void ActivateWorkspacePane(Guid id)
    {
        if (life.Ending) return;
        if (!state.TryActivate(screens.Visible, id, out var owner, out var current)) return;
        if (owner != state.DisplayedScreen)
        {
            navigation.SelectedScreen = owner;
            navigation.Invalidate();
        }
        navigation.ViewChanged();
        dismissSearch();
        save.Changed();
        redraw.Window();
        if (state.DisplayedScreen == owner) surface.ShowPaneLayout(current);
    }

    internal void FocusPane(Guid id)
    {
        if (life.Ending) return;
        // Rebuilding a zoomed layout can restore the old terminal's keyboard focus.
        // Finish that rebuild before selecting the destination pane.
        if (state.DisplayedScreen is Guid tab && state.ActiveLayout is { } layout &&
            layout.ActivePaneId != id && zoom.Restore(tab)) surface.RenderPaneZoom();
        ActivateWorkspacePane(id);
        if (state.ActiveLayout?.ActivePaneId == id) active.Terminal.Focus();
    }

    internal WorkspaceNode? VisiblePaneTree => VisiblePanes.Project(screens.Visible, state.Layouts) ?? state.ActiveLayout?.Root;

    internal Task FocusVisiblePaneAsync(WorkspaceNode? captured, Guid destination)
    {
        if (!life.Ending && captured is not null && captured == VisiblePaneTree) FocusPane(destination);
        return Task.CompletedTask;
    }

    internal Task ResizePaneAsync(WorkspaceLayout captured, Guid paneId, PaneDirection direction)
    {
        if (life.Ending || !WorkspaceActionTarget.IsCurrent(captured, state.ActiveLayout, paneId) ||
            !captured.TryResizeToward(paneId, direction, WorkspaceLayout.ResizeStep, out var next)) return Task.CompletedTask;
        surface.ShowPaneLayout(next);
        return Task.CompletedTask;
    }

    internal Task EqualizePaneSplitsAsync(WorkspaceLayout captured, Guid paneId)
    {
        if (life.Ending || !WorkspaceActionTarget.IsCurrent(captured, state.ActiveLayout, paneId) || !captured.TryEqualize(out var next)) return Task.CompletedTask;
        surface.ShowPaneLayout(next);
        return Task.CompletedTask;
    }

    internal Task TogglePaneZoomAsync(WorkspaceLayout captured, Guid paneId)
    {
        if (life.Ending || !WorkspaceActionTarget.IsCurrent(captured, state.ActiveLayout, paneId)) return Task.CompletedTask;
        if (state.DisplayedScreen is not Guid tab) return Task.CompletedTask;
        zoom.Toggle(tab, paneId);
        surface.RenderPaneZoom();
        return Task.CompletedTask;
    }

    internal void SwapWithNext(Guid id)
    {
        if (state.ActiveLayout is not { } layout) return;
        var target = layout.Panes.SkipWhile(item => item.PaneId != id).Skip(1).FirstOrDefault() ?? layout.Panes[0];
        if (layout.TrySwap(id, target.PaneId, out var changed)) surface.ShowPaneLayout(changed);
    }
}
