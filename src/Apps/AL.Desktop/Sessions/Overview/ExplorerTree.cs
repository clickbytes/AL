namespace AL.Desktop;

internal sealed record ExplorerLabels(PaneIdentities Identities, ScreenNames ScreenNames,
    WindowSnapshotMap Markers, WindowTheme Theme)
{
    internal bool Contrast => Theme.Committed.Name == "Contrast";
}

/// <summary>Builds the Explorer hierarchy from open screens and the current attachment of each pane.</summary>
internal sealed class ExplorerTree(IOpenWindows windows, AgentAccounts accounts, AgentStates agents,
    Func<IOpenWindow, ExplorerLabels> details)
{
    internal Dictionary<Guid, TerminalPlace> Places()
    {
        var places = new Dictionary<Guid, TerminalPlace>();
        foreach (var window in windows.All)
        {
            if (window.Phases.IsRestoringLayout) continue;
            var names = details(window).Identities.Names;
            var number = 0;
            foreach (var tab in window.Screens.Views)
            {
                number++;
                var name = window.Workspace.DisplayName ?? "Session";
                if (window.Panes.Layouts.GetValueOrDefault(tab.ViewId) is not { } layout) continue;
                foreach (var leaf in layout.Panes)
                    if ((window.Panes.Views.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id ?? leaf.SessionId) is { } id)
                        places.TryAdd(id, new(name, number, names.GetValueOrDefault(leaf.PaneId)));
            }
        }
        return places;
    }

    internal IReadOnlyList<OverviewNode> Items()
    {
        var items = new List<OverviewNode>();
        var open = windows.All.Where(w => w == windows.Own ||
            !w.Phases.IsRestoringLayout && w.Screens.Views.Count > 0).ToArray();
        foreach (var group in open.GroupBy(w => w.Workspace.Id))
        {
            var current = group.Key == windows.Own.Workspace.Id;
            var owner = current ? windows.Own : group.First();
            var count = group.Sum(w => w.Screens.Views.Count);
            items.Add(new(owner, Guid.Empty, null, WorkspaceMarkerCaption.Format(owner.Workspace.DisplayName ?? "Session",
                owner.Workspace.SessionMarkerId, details(windows.Own).Contrast),
                $"{count} {(count == 1 ? "screen" : "screens")}", current, count,
                Agent: agents.Urgent(group.SessionsOf(group.Key))));
            var windowNumber = 0;
            foreach (var window in group)
                AppendScreenNodes(window, items, window == windows.Own, group.Count() > 1 ? ++windowNumber : 0);
        }
        return items;
    }

    private void AppendScreenNodes(IOpenWindow window, List<OverviewNode> items, bool local, int windowNumber)
    {
        var number = 0;
        var names = details(window);
        foreach (var tab in window.Screens.Views)
        {
            var layout = window.Panes.Layouts.GetValueOrDefault(tab.ViewId);
            var active = local && tab.ViewId == window.Panes.DisplayedScreen;
            var count = layout?.Panes.Count ?? 1;
            var title = (windowNumber > 0 ? $"W{windowNumber} · " : "") +
                WorkspaceMarkerCaption.Format(names.ScreenNames.Title(tab.ViewId, number),
                    names.Markers.MarkerId(tab.ViewId),
                    names.Contrast);
            items.Add(new(window, tab.ViewId, null, title, count == 1 ? "1 pane" : $"{count} panes", active, count,
                Agent: agents.Urgent(window.Panes.SessionsOf(tab))));
            number++;
            if (layout is null) continue;
            foreach (var leaf in layout.Panes)
            {
                var owner = window.Panes.Views.GetValueOrDefault(leaf.PaneId)?.Controller;
                var terminal = owner?.Current;
                var profile = terminal?.Shell ?? names.Identities.Saved.GetValueOrDefault(leaf.PaneId)?.ProfileId;
                var role = terminal switch
                {
                    null => "Not connected",
                    { Exited: true } => "Ended",
                    { CanWrite: false } => "Read-only",
                    _ => owner!.CanWrite ? "" : "Syncing"
                };
                var shell = profile is null ? "Terminal" : AgentPaneTitle.ShellLabel(profile);
                var detail = terminal is null ? role
                    : string.Join(" · ", new[] { shell, $"PID {terminal.ProcessId}", role }.Where(part => part.Length > 0));
                var account = accounts.LabelFor(terminal?.Id ?? leaf.SessionId ?? Guid.Empty);
                var label = names.Identities.Names.GetValueOrDefault(leaf.PaneId) is { } custom
                    ? AgentPaneTitle.Named(custom, account)
                    : account is null ? shell : AgentPaneTitle.Compose(profile ?? "generic", account);
                items.Add(new(window, tab.ViewId, leaf.PaneId, label,
                    detail, active && leaf.PaneId == layout.ActivePaneId, 0,
                    role,
                    Agent: (terminal?.Id ?? leaf.SessionId) is { } id ? agents.Find(id) : null));
            }
        }
    }
}
