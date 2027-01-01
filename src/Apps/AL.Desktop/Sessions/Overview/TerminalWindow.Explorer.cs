using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Dictionary<Guid, string> screenNames = [];

    private string ScreenTitle(Guid id, int index) => screenNames.GetValueOrDefault(id) ?? $"Screen {index + 1}";

    private static MenuItem RenameItem(string label, Func<Task> action)
    {
        var item = new MenuItem { Header = label };
        item.Click += async (_, _) => await action();
        return item;
    }

    private async Task RenameSessionAsync()
    {
        if (closing || Phases.IsRestoringLayout) return;
        var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(Dialogs, "Rename session", "Session name", "Rename",
            Workspace.DisplayName, Workspace.SessionMarkerId);
        if (closing || accepted is null) return;
        var (name, markerId) = accepted.Value;
        try
        {
            using var renaming = statusBar.Activity.Begin("Renaming session…");
            await Task.Run(() => WorkspaceStorage.Catalog().SetName(Workspace.Id, name));
            foreach (var window in PreferenceWindows().Where(window => window.Workspace.Id == Workspace.Id))
            {
                window.Workspace.SessionMarkerId = markerId;
                window.MarkMainSnapshotDirty();
            }
            RenameOpenSession(Workspace.Id, name);
            if (!closing && tools.Current == "Sessions") await catalogView.RefreshAsync(Workspace.Id);
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) Notify($"Could not rename session. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    private async Task RenameNodeAsync(Guid screen, Guid? pane)
    {
        bool Exists() => !closing && !Phases.IsRearranging && !Phases.IsRestoringLayout && tabs.FindView(screen) is not null &&
            (pane is null || layouts.GetValueOrDefault(screen)?.Panes.Any(p => p.PaneId == pane) == true);
        if (!Exists()) return;
        var names = pane is null ? screenNames : paneNames;
        var key = pane ?? screen;
        var title = pane is null ? "Rename screen" : "Rename pane";
        string? value;
        if (pane is null)
        {
            var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(Dialogs, title, "Display name", "Rename",
                names.GetValueOrDefault(key), snapshotMap.MarkerId(screen));
            if (accepted is null || !Exists()) return;
            value = accepted.Value.Name;
            snapshotMap.SetMarkerId(screen, accepted.Value.MarkerId);
        }
        else
        {
            value = await WorkspaceSnapshotDialog.NameAsync(Dialogs, title, "Display name", "Rename", names.GetValueOrDefault(key));
            if (value is null || !Exists()) return;
        }
        names[key] = value;
        if (pane is Guid paneId && panes.TryGetValue(paneId, out var view)) view.SetDisplayName(value);
        RefreshPrimaryPaneHeader();
        MarkMainSnapshotDirty();
        RefreshSessionTabs();
        RefreshInputTarget();
    }

    internal ContextMenu CreateExplorerMenu(OverviewNode node)
    {
        if (node.ProjectId is Guid project)
        {
            var clear = RenameItem("Clear project folder", () => ChangeProjectFolderAsync(project, null));
            var projectMenu = new ContextMenu
            {
                Items = { RenameItem("New session in project…", () => NewSessionAsync(project)),
                    RenameItem("Agents in project…", () => OpenAgentHistoryAsync(project)),
                    RenameItem("Set project folder…", () => SetProjectFolderAsync(project)), clear,
                    RenameItem("Rename project…", () => RenameProjectAsync(project)),
                    RenameItem("Edit project CPU default…", () => EditProjectCpuAsync(project)),
                    RenameItem("Delete project…", () => DeleteProjectAsync(project)) }
            };
            projectMenu.Opening += (_, _) => clear.IsEnabled = projectFolders.ContainsKey(project);
            return projectMenu;
        }
        if (node.Screen == Guid.Empty)
        {
            var sessionMenu = SessionTabMenu();
            if (projectCatalog is { Projects.Count: > 0 })
                sessionMenu.Items.Add(RenameItem(ProjectFor(Workspace.Id) is null ? "Assign to project…" : "Move to project…",
                    MoveSessionToProjectAsync));
            if (ProjectFor(Workspace.Id) is not null)
                sessionMenu.Items.Add(RenameItem("Remove from project", RemoveSessionFromProjectAsync));
            return sessionMenu;
        }
        return ScreenTabMenu(node.Screen);
    }

    /// <summary>Shows the pane of a node and opens the menu that the pane itself has.</summary>
    internal async Task OpenPaneNodeMenuAsync(OverviewNode node)
    {
        await OpenExplorerNodeAsync(node);
        if (closing || node.Pane is not Guid pane || displayedTab != node.Screen || ActiveViewId != pane) return;
        Control target = panes.TryGetValue(pane, out var view) ? view : terminal;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => target.ContextMenu?.Open(target),
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void AddEndTerminal(ContextMenu menu, Guid screen, Guid? pane = null)
    {
        var end = new MenuItem { Header = "End terminal…", IsEnabled = false };
        Func<bool>? stillSelected = null;
        bool Available() => !tools.IsVisible && displayedTab == screen && (pane is null || ActiveViewId == pane) &&
            ActionBlocker(AL.Commands.CapabilityRegistry.EndSession, ActiveViewId) is null;
        menu.Opening += (_, _) =>
        {
            stillSelected = CapturePaletteTarget(ActiveViewId);
            end.IsEnabled = Available();
        };
        end.Click += async (_, _) =>
        {
            if (stillSelected?.Invoke() == true && Available())
                await RunWorkspaceActionAsync(AL.Commands.CapabilityRegistry.EndSession, ActiveViewId);
        };
        menu.Items.Add(end);
    }

    internal async Task OpenExplorerNodeAsync(OverviewNode node)
    {
        if (closing || Phases.IsRestoringLayout || !IsVisible) return;
        BringForward();
        if (node.Screen == Guid.Empty) FocusOpenSession(Workspace.Id);
        else await SelectOverviewNodeAsync(node);
    }

    internal Task RenameExplorerNodeAsync(OverviewNode node) =>
        node.ProjectId is Guid project ? RenameProjectAsync(project) :
        node.Screen == Guid.Empty ? RenameSessionAsync() : RenameNodeAsync(node.Screen, node.Pane);

}
