using AL.Session.Contracts;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private SessionOverviewView? sessionOverview;
    private SessionOverviewPresenter overviewPresenter => field ??= new(Services.Accounts, Services.AgentStates);
    private readonly OverviewCapacityPresenter overviewCapacity = new();
    // Read from storage, so they arrive after the list of the host.
    private IReadOnlyDictionary<Guid, TerminalPlace> savedPlaces = new Dictionary<Guid, TerminalPlace>();
    private IReadOnlyDictionary<Guid, string> terminalFolders = new Dictionary<Guid, string>();
    private readonly HashSet<Guid> factsRead = [];
    private bool readingFacts;

    private Control BuildSessionOverview()
    {
        var view = new SessionOverviewView(Text, Muted, ThemeSelected, ThemeBorder, Accent, ThemeAlert, agentBrushes)
        {
            TerminalAction = RunOverviewActionAsync,
            NewProject = NewProjectAsync,
            EndBackground = EndBackgroundTerminalsAsync,
            OpenTool = tool => _ = OpenWorkspaceToolAsync(tool)
        };
        sidebar.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            overviewCapacity.Clear();
            if (sidebar.IsVisible)
            {
                factsRead.Clear();
                UpdateScreenOverview();
                _ = RefreshProjectsAsync();
                RefreshOverviewDomains(view);
            }
        };
        Opened += (_, _) => _ = RefreshProjectsAsync();
        Closed += (_, _) => overviewCapacity.Clear();
        sessionOverview = view;
        return view;
    }

    private void RefreshSessionOverview(IReadOnlyList<SessionInfo> sessions, SessionController? activePanel,
        Func<Guid, SessionController?>? findPanel = null)
    {
        if (sessionOverview is not { } view) return;
        var generation = controller.Generation;
        if (sidebar.IsVisible && generation != overviewCapacity.Generation && generation != Guid.Empty)
            RefreshOverviewDomains(view);
        if (sidebar.IsVisible && !readingFacts && generation != Guid.Empty &&
            sessions.Any(session => !factsRead.Contains(session.Id)))
            _ = UiCommand.RunAsync(() => ReadTerminalFactsAsync(generation, sessions.Select(session => session.Id).ToArray()),
                "Read terminal places");
        var openPlaces = OpenTerminalPlaces();
        var rows = overviewPresenter.Rows(sessions, generation, controller.Connected, activePanel?.ActiveWriter?.Id, id =>
        {
            var panel = activePanel?.Current?.Id == id ? activePanel : findPanel?.Invoke(id);
            return panel?.Generation == generation && panel.Current?.Id == id ? panel.Current : null;
        }, id => new(openPlaces.GetValueOrDefault(id) ?? savedPlaces.GetValueOrDefault(id),
            terminalFolders.GetValueOrDefault(id)));
        view.Update(rows, controller.Connected, controller.Connected && !controller.Busy);
        if (!controller.Connected)
        {
            overviewCapacity.Clear();
            view.UpdateDomains("Limit group capacities unknown.");
        }
    }

    private Dictionary<Guid, TerminalPlace> OpenTerminalPlaces()
    {
        var places = new Dictionary<Guid, TerminalPlace>();
        foreach (var window in OpenSessionWindows())
        {
            if (window.Phases.IsRestoringLayout) continue;
            var number = 0;
            foreach (var tab in window.tabs.Views)
            {
                number++;
                var name = window.Workspace.DisplayName ?? "Session";
                if (window.layouts.GetValueOrDefault(tab.ViewId) is not { } layout)
                {
                    if (!tab.IsRestored) places.TryAdd(tab.SessionId, new(name, number, window.paneNames.GetValueOrDefault(tab.ViewId)));
                    continue;
                }
                foreach (var leaf in layout.Panes)
                    if ((window.panes.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id ?? leaf.SessionId) is { } id)
                        places.TryAdd(id, new(name, number, window.paneNames.GetValueOrDefault(leaf.PaneId)));
            }
        }
        return places;
    }

    private async Task ReadTerminalFactsAsync(Guid generation, Guid[] sessions)
    {
        readingFacts = true;
        try
        {
            // A session with a window says itself where its panes are.
            var open = OpenSessionWindows().Where(window => window.tabs.Views.Count > 0)
                .Select(window => window.Workspace.Id).ToHashSet();
            var (places, folders) = await Task.Run(() =>
            {
                var store = WorkspaceStorage.Folders();
                var found = new Dictionary<Guid, string>();
                foreach (var id in sessions)
                    if (TerminalFolders.Resolve(store, new(generation, id), "") is { Length: > 0 } folder)
                        found[id] = folder;
                return (SessionSummaryReader.Stored().Places(generation, open), found);
            });
            savedPlaces = places;
            terminalFolders = folders;
        }
        // The rows stay without their folders and saved places when storage cannot be read.
        catch (Exception e) when (RecoveryError(e)) { }
        finally
        {
            factsRead.UnionWith(sessions);
            readingFacts = false;
        }
        if (!closing) Refresh();
    }

    private void UpdateScreenOverview()
    {
        if (!sidebar.IsVisible || sessionOverview is null) return;
        var items = new List<OverviewNode>();
        var windows = OpenSessionWindows().Where(w => w == this ||
            !w.Phases.IsRestoringLayout && w.tabs.Views.Count > 0).ToArray();
        foreach (var group in windows.GroupBy(w => w.Workspace.Id))
        {
            var current = group.Key == Workspace.Id;
            var owner = current ? this : group.First();
            var count = group.Sum(w => w.tabs.Views.Count);
            items.Add(new(owner, Guid.Empty, null, WorkspaceMarkerCaption.Format(owner.Workspace.DisplayName ?? "Session",
                owner.Workspace.SessionMarkerId, committedTheme.Name == "Contrast"),
                $"{count} {(count == 1 ? "screen" : "screens")}", current, count,
                Agent: WorkspaceAgent(group.Key, group)));
            var windowNumber = 0;
            foreach (var window in group)
                window.AppendScreenNodes(items, window == this, group.Count() > 1 ? ++windowNumber : 0);
        }
        sessionOverview.UpdateScreens(GroupExplorerProjects(items));
    }

    private void AppendScreenNodes(List<OverviewNode> items, bool local, int windowNumber)
    {
        var number = 0;
        foreach (var tab in tabs.Views)
        {
            var layout = layouts.GetValueOrDefault(tab.ViewId);
            var active = local && tab.ViewId == displayedTab;
            var count = layout?.Panes.Count ?? 1;
            var title = (windowNumber > 0 ? $"W{windowNumber} · " : "") +
                WorkspaceMarkerCaption.Format(ScreenTitle(tab.ViewId, number), snapshotMap.MarkerId(tab.ViewId),
                    committedTheme.Name == "Contrast");
            items.Add(new(this, tab.ViewId, null, title, count == 1 ? "1 pane" : $"{count} panes", active, count,
                Agent: Services.AgentStates.Urgent(ScreenTerminals(tab))));
            number++;
            if (layout is null) continue;
            foreach (var leaf in layout.Panes)
            {
                var owner = panes.GetValueOrDefault(leaf.PaneId)?.Controller;
                if (owner is null && tab.ViewId == PrimaryViewId) owner = controller;
                var terminal = owner?.Current ?? (owner is null && !tab.IsRestored
                    ? controller.Sessions.FirstOrDefault(s => s.Id == leaf.SessionId) : null);
                var profile = terminal?.Shell ?? restoredPaneBindings.GetValueOrDefault(leaf.PaneId)?.ProfileId;
                var role = terminal switch
                {
                    null => "Not connected",
                    { Exited: true } => "Ended",
                    _ when owner is null => "In background",
                    { CanWrite: false } => "Read-only",
                    _ => owner.CanWrite ? "" : "Syncing"
                };
                var shell = profile is null ? "Terminal" : AgentPaneTitle.ShellLabel(profile);
                var detail = terminal is null ? role
                    : string.Join(" · ", new[] { shell, $"PID {terminal.ProcessId}", role }.Where(part => part.Length > 0));
                var account = Services.Accounts.LabelFor(terminal?.Id ?? leaf.SessionId ?? Guid.Empty);
                var label = paneNames.GetValueOrDefault(leaf.PaneId) is { } custom
                    ? AgentPaneTitle.Named(custom, account)
                    : account is null ? shell : AgentPaneTitle.Compose(profile ?? "generic", account);
                items.Add(new(this, tab.ViewId, leaf.PaneId, label,
                    detail, active && leaf.PaneId == layout.ActivePaneId, 0,
                    role == "In background" ? "" : role,
                    Agent: (terminal?.Id ?? leaf.SessionId) is { } id ? Services.AgentStates.Find(id) : null));
            }
        }
    }

    private async Task SelectOverviewNodeAsync(OverviewNode node)
    {
        if (closing || controller.Busy || Phases.IsRearranging || tabs.FindView(node.Screen) is null) return;
        if (node.Pane is Guid visible && AL.Workspaces.WorkspaceScreenLayoutOperations.Leaves(screens.Visible).Contains(node.Screen)
            && layouts.TryGetValue(node.Screen, out var layout) && layout.Panes.Any(leaf => leaf.PaneId == visible))
        {
            tools.ReturnToTerminal();
            ActivateWorkspacePane(visible);
        }
        else if (node.Screen != displayedTab) await SelectViewAsync(node.Screen);
        else tools.ReturnToTerminal();
        if (closing || displayedTab != node.Screen || Phases.IsRearranging || controller.Busy) return;
        if (node.Pane is Guid pane)
        {
            if (ActiveLayout?.Panes.Any(leaf => leaf.PaneId == pane) != true) return;
            ActivateWorkspacePane(pane);
        }
        if (narrow && sidebar.IsVisible) ToggleOverview();
        RestoreWorkspaceFocus();
    }

    private void FocusSessionOverview()
    {
        if (sessionOverview is not { } view) return;
        view.FocusList();

    }

    private void RefreshOverviewDomains(SessionOverviewView view)
    {
        if (closing || !controller.Connected || controller.Generation == Guid.Empty) return;
        var generation = controller.Generation;
        _ = overviewCapacity.RefreshAsync(generation, controller.ReadDomainsAsync, message =>
        {
            if (!closing && controller.Generation == generation && sidebar.IsVisible) view.UpdateDomains(message);
        });
    }
}
