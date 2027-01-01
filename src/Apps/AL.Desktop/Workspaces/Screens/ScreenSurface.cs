using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Hosts the visible split tree. A hidden screen keeps its panes but releases its layout controls.</summary>
internal sealed class ScreenSurface(ScreenLayoutState screens, Dictionary<Guid, WorkspaceLayoutView> views,
    WindowPaneState state, PaneZoomState zoom, Border surface, Border empty, WorkspaceTabs tabs,
    ILayoutSaver save, Action cancelDrag, Func<WorkspaceLayout, IReadOnlyDictionary<Guid, string>> names)
{
    private ScreenLayoutView? screenSurface;

    internal void ClearScreens()
    {
        screenSurface?.ClearLayout();
        foreach (var view in views.Values) view.ClearLayout();
        views.Clear();
        surface.Child = null;
        screens.Clear();
    }

    private WorkspaceLayoutView ResolveScreen(Guid id)
    {
        if (views.TryGetValue(id, out var existing)) return existing;
        var view = new WorkspaceLayoutView(
            pane => state.Views.GetValueOrDefault(pane.PaneId) as Control ?? new Border(),
            (splitId, ratio) =>
            {
                if (!state.Layouts.TryGetValue(id, out var current) || !current.TryResize(splitId, ratio, out var next))
                    return;
                state.Layouts[id] = next;
                views.GetValueOrDefault(id)?.ShowLayout(next);
                save.Changed();
            });
        views.Add(id, view);
        view.ShowLayout(state.Layouts[id]);
        return view;
    }

    internal void DisplayTabLayout(WorkspaceTab? tab)
    {
        zoom.ClearForViewChange(tab?.ViewId);
        if (tab?.ViewId != state.DisplayedScreen) cancelDrag();
        state.DisplayedScreen = tab?.ViewId;
        if (tab is null)
        {
            if (surface.Child != empty)
            {
                ClearScreens();
                surface.Child = empty;
            }
            return;
        }

        screens.Select(tab.ViewId, tabs.Views.Select(v => v.ViewId));
        RenderScreens();
        ShowPaneLayout(state.Layouts[tab.ViewId]);
    }

    internal void RenderScreens()
    {
        if (screens.Visible is not { } tree) return;
        var visible = WorkspaceScreenLayoutOperations.Leaves(tree).ToHashSet();
        foreach (var old in views.Keys.Where(id => !visible.Contains(id)).ToArray())
        {
            views[old].ClearLayout();
            views.Remove(old);
        }
        screenSurface ??= new ScreenLayoutView(ResolveScreen, resized =>
        {
            screens.SetLayout(resized);
            save.Changed();
        });
        if (surface.Child != screenSurface) surface.Child = screenSurface;
        screenSurface.ShowLayout(tree);
    }

    internal void ShowPaneLayout(WorkspaceLayout layout)
    {
        if (state.DisplayedScreen is not Guid tab) return;
        if (!ReferenceEquals(state.Layouts.GetValueOrDefault(tab), layout)) save.Changed();
        state.Layouts[tab] = layout;
        RenderPaneZoom();
        RefreshPaneNames();
        foreach (var (id, pane) in state.Views)
            pane.SetActive(id == layout.ActivePaneId);
    }

    internal void RenderPaneZoom()
    {
        if (state.DisplayedScreen is not Guid tab || state.ActiveLayout is not { } layout || !views.TryGetValue(tab, out var view)) return;
        view.ShowLayout(zoom.Display(tab, layout));
        MarkZoomedPane();
    }

    private void MarkZoomedPane()
    {
        foreach (var (id, view) in state.Views)
            view.Header.IsZoomed = state.DisplayedScreen is Guid screen && zoom.IsZoomed(screen, id);
    }

    internal void RefreshPaneNames()
    {
        foreach (var screen in views.Keys)
        {
            if (!state.Layouts.TryGetValue(screen, out var layout)) continue;
            var displayNames = names(layout);
            foreach (var leaf in layout.Panes)
                if (state.Views.TryGetValue(leaf.PaneId, out var pane))
                    pane.SetDisplayName(displayNames.GetValueOrDefault(leaf.PaneId));
        }
        MarkZoomedPane();
    }
}
