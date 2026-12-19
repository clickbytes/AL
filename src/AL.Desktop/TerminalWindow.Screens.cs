using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly ScreenLayoutState screens = new();
    private readonly Dictionary<Guid, WorkspaceLayoutView> screenViews = [];
    private ScreenLayoutView? screenSurface;
    private Guid? PrimaryViewId => tabs.FindSession(controller.Current?.Id)?.ViewId;

    private void ClearScreens()
    {
        screenSurface?.ClearLayout();
        foreach (var view in screenViews.Values) view.ClearLayout();
        screenViews.Clear();
        workspaceSurface.Child = null;
        screens.Clear();
    }

    private WorkspaceLayoutView ResolveScreen(Guid id)
    {
        if (screenViews.TryGetValue(id, out var existing)) return existing;
        var view = new WorkspaceLayoutView(
            pane => panes.TryGetValue(pane.PaneId, out var control) ? control : primaryPaneContent,
            (splitId, ratio) =>
            {
                if (!layouts.TryGetValue(id, out var current) || !current.TryResize(splitId, ratio, out var next))
                    return;
                layouts[id] = next;
                screenViews.GetValueOrDefault(id)?.ShowLayout(next);
                MarkMainSnapshotDirty();
            });
        screenViews.Add(id, view);
        view.ShowLayout(layouts[id]);
        return view;
    }

    private void DisplayTabLayout(WorkspaceTab? tab)
    {
        if (tab?.ViewId != displayedTab) CancelPaneDrag();
        displayedTab = tab?.ViewId;
        if (tab is null)
        {
            if (workspaceSurface.Child != primaryPaneContent)
            {
                ClearScreens();
                workspaceSurface.Child = primaryPaneContent;
            }
            return;
        }
        if (!layouts.ContainsKey(tab.ViewId))
        {
            var first = new WorkspacePane(tab.ViewId, tab.SessionId);
            if (!WorkspaceLayout.TryRestore(first, first.PaneId, out var initial)) return;
            layouts.Add(tab.ViewId, initial);
        }

        screens.Select(tab.ViewId, tabs.Views.Select(v => v.ViewId));
        RenderScreens();
        ShowPaneLayout(layouts[tab.ViewId]);
    }

    private void RenderScreens()
    {
        if (screens.Visible is not { } tree) return;
        var visible = WorkspaceScreenLayoutOperations.Leaves(tree).ToHashSet();
        foreach (var old in screenViews.Keys.Where(id => !visible.Contains(id)).ToArray())
        {
            screenViews[old].ClearLayout();
            screenViews.Remove(old);
        }
        screenSurface ??= new ScreenLayoutView(ResolveScreen, resized =>
        {
            screens.SetLayout(resized);
            MarkMainSnapshotDirty();
        });
        if (workspaceSurface.Child != screenSurface) workspaceSurface.Child = screenSurface;
        screenSurface.ShowLayout(tree);
    }

    private void ShowPaneLayout(WorkspaceLayout layout)
    {
        if (displayedTab is not Guid tab) return;
        if (!ReferenceEquals(layouts.GetValueOrDefault(tab), layout)) MarkMainSnapshotDirty();
        layouts[tab] = layout;
        screenViews.GetValueOrDefault(tab)?.ShowLayout(layout);
        RefreshPrimaryPaneHeader();
        foreach (var (id, pane) in panes)
        {
            pane.SetDisplayName(paneNames.GetValueOrDefault(id));
            pane.SetActive(id == layout.ActivePaneId);
        }
    }

    private void ActivateWorkspacePane(Guid id)
    {
        if (closing) return;
        var owner = WorkspaceScreenLayoutOperations.Leaves(screens.Visible)
            .FirstOrDefault(candidate => layouts.TryGetValue(candidate, out var layout) &&
                layout.Panes.Any(leaf => leaf.PaneId == id));
        if (owner == Guid.Empty || !layouts.TryGetValue(owner, out var current)) return;
        if (displayedTab == owner && id == current.ActivePaneId) return;
        if (current.ActivePaneId != id && !current.TryActivate(id, out current)) return;
        if (owner != displayedTab)
        {
            restoredTabSelection = tabs.FindView(owner)?.IsRestored == true ? owner : null;
            entries = null;
        }
        layouts[owner] = current;
        activeViewRevision++;
        search.Dismiss(false);
        MarkMainSnapshotDirty();
        Refresh();
        if (displayedTab == owner) ShowPaneLayout(current);
    }

    private IEnumerable<WorkspaceCommand> ScreenCommands()
    {
        if (displayedTab is not Guid active || splitting || controller.Busy) yield break;
        foreach (var command in ScreenMoveCommands(active)) yield return command;
        var visible = WorkspaceScreenLayoutOperations.Leaves(screens.Root).ToHashSet();
        if (ActiveLayout is { Panes.Count: < WorkspaceLayout.MaximumPanes } current)
        {
            var generation = controller.Generation;
            foreach (var terminal in controller.Sessions.Where(entry => !entry.Exited &&
                layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == entry.Id))))
                yield return new($"Observe terminal below · {ShellName(terminal.Shell)} · {terminal.ProcessId}", "",
                    () => ObserveTerminalAsync(active, current.ActivePaneId, terminal.Id, generation));
        }
        for (int i = 0; i < tabs.Views.Count; i++)
        {
            var other = tabs.Views[i];
            if (visible.Contains(other.ViewId) || !layouts.ContainsKey(other.ViewId)) continue;
            var target = other.ViewId;
            yield return new($"Split view right · {ScreenTitle(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Horizontal));
            yield return new($"Split view down · {ScreenTitle(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Vertical));
        }
        if (visible.Count > 1)
        {
            yield return new(screens.IsMaximized ? "Restore screen split" : "Maximize screen", "",
                () => ToggleScreenAsync(active));
            yield return new("Show only this screen", "", () =>
            {
                if (displayedTab != active) return Task.CompletedTask;
                screens.SetLayout(new WorkspaceScreenLeaf(active));
                RenderScreens();
                MarkMainSnapshotDirty();
                ActiveTerminal.Focus();
                return Task.CompletedTask;
            });
        }
    }

    private Task ToggleScreenAsync(Guid active)
    {
        if (displayedTab == active && screens.ToggleMaximize(active))
        {
            tools.ReturnToTerminal();
            RenderScreens();
            ActiveTerminal.Focus();
        }
        return Task.CompletedTask;
    }

    private async Task ObserveTerminalAsync(Guid active, Guid anchor, Guid id, Guid generation)
    {
        if (closing || splitting || controller.Busy || active != displayedTab ||
            generation != controller.Generation || ActiveLayout?.ActivePaneId != anchor ||
            !layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == id))) return;
        splitting = true;
        var leaf = new WorkspacePane(Guid.NewGuid(), id);
        WorkspacePaneView? staged = new(leaf, ActivateWorkspacePane, committedTheme) { ExpectedGeneration = generation };
        try
        {
            await staged.ConnectAsync();
            if (closing || active != displayedTab || controller.Generation != generation ||
                staged.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != id ||
                ActiveLayout is not { } current || current.ActivePaneId != anchor ||
                !layouts.Values.Any(layout => layout.Panes.Any(candidate => candidate.SessionId == id)) ||
                !current.TrySplit(anchor, leaf, Guid.NewGuid(), WorkspaceAxis.Vertical, 50, out var split))
            {
                if (!closing) controller.SetMessage("Cannot observe the selected terminal.");
                return;
            }
            var view = staged;
            staged = null;
            view.Controller.Changed += RefreshActivePane;
            panes.Add(leaf.PaneId, view);
            ConfigurePaneMenu(leaf, view);
            ShowPaneLayout(split);
            ActivateWorkspacePane(leaf.PaneId);
            view.FocusTerminal();
        }
        finally
        {
            if (staged is not null) await staged.DisposeAsync();
            splitting = false;
        }
    }

    private async Task ShowScreenBesideAsync(Guid active, Guid target, WorkspaceSplitAxis axis)
    {
        if (closing || splitting || controller.Busy || active != displayedTab ||
            tabs.FindView(target) is not { } other || !layouts.TryGetValue(target, out var layout) ||
            WorkspaceScreenLayoutOperations.Leaves(screens.Root).Contains(target)) return;
        tools.ReturnToTerminal();
        splitting = true;
        WorkspacePaneView? staged = null;
        try
        {
            // The main grid can only appear once. Give the additional screen its own host view.
            if (!other.IsRestored && target != PrimaryViewId)
            {
                var leaf = layout.Panes.Single(p => p.PaneId == target);
                var original = controller.Sessions.FirstOrDefault(entry => entry.Id == other.SessionId);
                if (original is null || original.Exited) return;
                var generation = controller.Generation;
                staged = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme) { ExpectedGeneration = generation };
                if (fontSizes.TryGetValue(target, out var size)) staged.Terminal.TerminalFontSize = size;
                await staged.ConnectAsync();
                if (closing || displayedTab != active || tabs.FindView(target) != other ||
                    controller.Generation != generation || layouts.GetValueOrDefault(target) != layout ||
                    staged.Controller.Current is not { Exited: false } attached || attached.Id != original.Id)
                {
                    if (!closing) controller.SetMessage("Could not display the selected screen. Its original tab is unchanged.");
                    return;
                }
                if (original.CanWrite && attached.Epoch == original.Epoch)
                    await staged.Controller.TakeAsync();
                if (closing || displayedTab != active || tabs.FindView(target) != other ||
                    controller.Generation != generation || layouts.GetValueOrDefault(target) != layout) return;
                panes.Add(target, staged);
                ConfigurePaneMenu(leaf, staged);
                staged.Controller.Changed += RefreshActivePane;
                restoredPaneBindings[target] = new WorkspacePaneSnapshot(target, original.Shell, Session: new(generation, original.Id));
                tabs.KeepLayoutWithoutPrimary(target);
                staged = null;
            }
            if (!screens.ShowBeside(active, target, axis, 60)) return;
            entries = null;
            Refresh();
            MarkMainSnapshotDirty();
            ActiveTerminal.Focus();
        }
        finally
        {
            if (staged is not null) await staged.DisposeAsync();
            splitting = false;
        }
    }
}
