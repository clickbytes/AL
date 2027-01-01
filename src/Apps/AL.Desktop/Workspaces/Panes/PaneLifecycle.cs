namespace AL.Desktop;

/// <summary>Removes panes after a close, an exit or a move. An exit waits for any close already in progress.</summary>
internal sealed class PaneLifecycle(WindowPaneState state, PaneIdentities identities, WorkspaceTabs tabs,
    PanesClosing panesClosing, WindowNavigationState navigation, IWindowLife life, ILayoutSaver save,
    IRedraw redraw, IActivePane active, INavigator navigator, ScreenSurface surface, ScreenOrigins origins,
    Action refreshPane, Action dismissSearch, Action emptied)
{
    internal async Task<bool> RemovePaneAsync(Guid id, Guid? source = null)
    {
        if ((source ?? state.DisplayedScreen) is not Guid tab ||
            !state.TryRemove(tab, id, out var next, out var pane)) return false;
        identities.Forget(id);
        pane.StateChanged -= refreshPane;
        navigation.ViewChanged();
        dismissSearch();
        if (tab == state.DisplayedScreen)
        {
            surface.ShowPaneLayout(next);
            redraw.Window();
            active.Terminal.Focus();
        }
        save.Changed();
        await pane.DisposeAsync();
        return true;
    }

    internal void ScheduleExitedPane(Guid screen, Guid pane, bool wasDisplayed)
    {
        var adjacent = tabs.AdjacentView(screen, 1)?.ViewId;
        // Disposal waits for the output reader. Let it finish reporting the exit first.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            _ = UiCommand.RunAsync(CloseExitedAsync, "Close exited terminal"));

        async Task CloseExitedAsync()
        {
            // The close that ended this terminal removes the pane itself.
            var close = panesClosing.Finished(pane);
            var ours = !close.IsCompleted;
            await close;
            if (life.Ending || ours && tabs.FindView(screen) is null) return;
            if (state.Layouts.TryGetValue(screen, out var layout))
            {
                if (!layout.Panes.Any(leaf => leaf.PaneId == pane)) return;
                if (layout.Panes.Count > 1)
                {
                    await RemovePaneAsync(pane, screen);
                    return;
                }
            }
            tabs.RemoveView(screen);
            if (navigation.SelectedScreen == screen) navigation.SelectedScreen = null;
            await DisposeTabPanesAsync(screen);
            if (life.Ending) return;
            navigation.Invalidate();
            redraw.Window();
            if (wasDisplayed && state.DisplayedScreen is null && adjacent != screen && tabs.FindView(adjacent) is not null)
                await navigator.ShowScreenAsync(adjacent);
            // As after a close: a session whose last screen went has none, and its saved layout says so.
            if (tabs.Views.Count == 0) emptied();
            save.Changed();
        }
    }

    internal async Task DisposeTabPanesAsync(Guid tab)
    {
        origins.Remove(tab);
        if (!state.Layouts.Remove(tab, out var layout)) return;
        var pending = new List<Task>();
        foreach (var leaf in layout.Panes)
        {
            identities.Forget(leaf.PaneId);
            if (state.Views.Remove(leaf.PaneId, out var pane))
            {
                pane.StateChanged -= refreshPane;
                pending.Add(pane.DisposeAsync().AsTask());
            }
        }
        await Task.WhenAll(pending);
    }
}
