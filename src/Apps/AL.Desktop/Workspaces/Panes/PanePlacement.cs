namespace AL.Desktop;

/// <summary>Moves the existing view to a different screen without leaving its terminal.</summary>
internal sealed class PanePlacement(WindowPaneState state, WindowNavigationState navigation, WorkspaceTabs tabs,
    WindowPhases phases, SessionController host, ScreenNames names, ScreenOrigins origins,
    IReadOnlyDictionary<Guid, WorkspaceLayoutView> views, INavigator navigator, IActivePane active, IRedraw redraw,
    ILayoutSaver save, INotices notices, Action dismissSearch, Action rememberMovedLayout)
{
    internal IReadOnlyList<PaneScreenChoice> OtherScreens(Guid paneId) => tabs.Views
        .Select((tab, index) => (tab.ViewId, Index: index))
        .Where(screen => state.Layouts.GetValueOrDefault(screen.ViewId)?.Panes.Any(leaf => leaf.PaneId == paneId) != true)
        .Select(screen => new PaneScreenChoice(screen.ViewId, names.Title(screen.ViewId, screen.Index),
            state.Layouts.GetValueOrDefault(screen.ViewId)?.Panes.Count == WorkspaceLayout.MaximumPanes))
        .ToArray();

    // The view and its controller stay, so the terminal keeps running and keeps its writer.
    /// <param name="destination">Null for a new screen.</param>
    internal async Task MovePaneToScreenAsync(Guid paneId, Guid? destination)
    {
        if (phases.IsClosing || phases.IsChangingLayout || host.Busy || state.DisplayedScreen is not Guid source ||
            source == destination || !state.Views.ContainsKey(paneId) || state.ActiveLayout is not { } layout) return;
        using var moving = phases.Enter(WindowPhase.Moving, notices.Refuse);
        if (moving is null) return;
        var screen = destination ?? Guid.NewGuid();
        WorkspaceLayout? remaining, joined;
        if (destination is null)
        {
            if (!PaneToScreenMove.TryPlanAlone(layout, paneId, out remaining, out joined)) return;
        }
        else
        {
            if (!state.Layouts.TryGetValue(screen, out var target)) return;
            if (!PaneToScreenMove.TryPlan(layout, paneId, target, Guid.NewGuid(), out remaining, out joined))
            {
                notices.Post("The other screen has no room for this pane.", NoticeSeverity.Warning);
                return;
            }
        }
        // The view leaves the old screen before the new one shows it.
        var shown = views.GetValueOrDefault(source);
        if (remaining is null)
        {
            shown?.ClearLayout();
            state.Layouts.Remove(source);
            origins.Remove(source);
            tabs.RemoveView(source);
            if (navigation.SelectedScreen == source) navigation.SelectedScreen = null;
        }
        else
        {
            state.Layouts[source] = remaining;
            shown?.ShowLayout(remaining);
        }
        state.Layouts[screen] = joined;
        if (destination is null) tabs.Add(screen);
        views.GetValueOrDefault(screen)?.ShowLayout(joined);
        dismissSearch();
        navigation.ViewChanged();
        navigation.Invalidate();
        redraw.Window();
        save.Changed();
        rememberMovedLayout();
        moving.Dispose();
        await navigator.ShowScreenAsync(screen);
        if (phases.IsClosing) return;
        navigator.ActivatePane(paneId);
        active.Terminal.Focus();
    }
}
