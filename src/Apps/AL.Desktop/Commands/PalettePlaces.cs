namespace AL.Desktop;

internal sealed class PaletteLabels(
    WorkspaceContext workspace, WorkspaceTabs tabs, ScreenNames screenNames, IPanes panes, PaneIdentities identities,
    AgentPaneTitle titles, Func<WorkspaceLayout, IReadOnlyDictionary<Guid, string>> displayed)
{
    internal string Session() => workspace.DisplayName ?? "Session";

    internal string Screen(Guid id)
    {
        var index = tabs.Views.ToList().FindIndex(tab => tab.ViewId == id);
        return $"{Session()} / {screenNames.Title(id, index)}";
    }

    internal string Pane(Guid screen, Guid pane)
    {
        var layout = panes.Layouts.GetValueOrDefault(screen);
        // The name of the pane's header; a pane without a terminal is named by what it last showed.
        if (layout is not null && displayed(layout).TryGetValue(pane, out var shown)) return shown;
        if (identities.Saved.GetValueOrDefault(pane) is { } saved) return titles.Saved([saved])[saved.Id];
        if (identities.Names.TryGetValue(pane, out var name)) return name;
        var index = layout?.Panes.ToList().FindIndex(item => item.PaneId == pane) ?? -1;
        return index >= 0 ? $"Pane {index + 1}" : "Pane";
    }
}

// A snapshot of open windows for one palette. Actions recheck membership before handing over focus.
internal sealed record PaletteWindow(IOpenWindow Source, Guid Id, PaletteLabels Labels, Action Focus);

internal sealed class PalettePlaces(
    IOpenWindows open, WorkspaceToolHost tools, PaletteLabels labels,
    Func<IReadOnlyList<PaletteWindow>> list)
{
    // Going to another session, window, screen or pane.
    internal IEnumerable<WorkspaceCommand> Commands(CommandAvailability state)
    {
        var windows = list();
        var ownWindow = open.Own;
        foreach (var window in windows.DistinctBy(window => window.Source.Workspace.Id))
        {
            var id = window.Source.Workspace.Id;
            if (id == ownWindow.Workspace.Id || !windows.Any(w => w.Source.Workspace.Id == id && w.Source.Screens.Views.Count > 0)) continue;
            yield return new("Go to session", "", () =>
            {
                open.GoTo(id);
                return Task.CompletedTask;
            }, "switch workspace", PaletteCategory.Session, window.Labels.Session(), Id: "session.switch",
                TargetId: id, PerObject: true);
        }

        var windowNumber = 0;
        foreach (var window in windows)
        {
            if (window.Source.Place.IsShown) windowNumber++;
            var label = $"Window {windowNumber} · {window.Labels.Session()}";
            if (window.Source != ownWindow && window.Source.Place.IsShown)
                yield return new("Go to window", "", () =>
                {
                    if (open.All.Contains(window.Source)) window.Focus();
                    return Task.CompletedTask;
                }, "switch", PaletteCategory.Window, label, Id: "window.switch", TargetId: window.Id,
                    PerObject: true);
            if (window.Source.Workspace.Id != ownWindow.Workspace.Id) continue;

            var seen = new HashSet<Guid>();
            var number = 0;
            foreach (var tab in window.Source.Screens.Views)
            {
                var screen = tab.ViewId;
                if (!seen.Add(screen)) continue;
                number++;
                // The first nine screens of this window are the targets of the screen shortcuts.
                var own = window.Source == ownWindow && number <= 9;
                yield return new("Go to screen", "", async () =>
                {
                    if (!open.All.Contains(window.Source) || window.Source.Screens.FindView(screen) is null) return;
                    window.Focus();
                    await window.Source.Navigator.ShowScreenAsync(screen);
                }, $"switch select tab screen {number}", PaletteCategory.Screen, window.Labels.Screen(screen),
                    Id: own ? WorkspaceActionIds.ScreenSelect : "screen.switch", TargetId: screen,
                    Variant: own ? $"{number}" : window.Id.ToString("N"), PerObject: true);
            }
        }

        if (ownWindow.Panes.DisplayedScreen is not Guid activeScreen || ownWindow.Panes.ActiveLayout is not { } layout) yield break;
        foreach (var leaf in layout.Panes)
        {
            var pane = leaf.PaneId;
            if (pane == layout.ActivePaneId) continue;
            yield return new("Go to pane", "", () =>
            {
                if (!tools.IsVisible && ownWindow.Panes.DisplayedScreen == activeScreen &&
                    ownWindow.Panes.ActiveLayout?.Panes.Any(item => item.PaneId == pane) == true)
                    ownWindow.Navigator.FocusPane(pane);
                return Task.CompletedTask;
            }, "focus select terminal panel", PaletteCategory.Pane,
                $"{labels.Screen(activeScreen)} / {labels.Pane(activeScreen, pane)}",
                state.Screen, "pane.focus", TargetId: pane, PerObject: true);
        }
    }
}
