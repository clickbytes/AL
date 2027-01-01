using AL.Commands;
using AL.Session.Contracts;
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
        paneZoom.ClearForViewChange(tab?.ViewId);
        if (tab?.ViewId != displayedTab) CancelPaneDrag();
        paneState.DisplayedScreen = tab?.ViewId;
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
        RenderPaneZoom();
        RefreshPrimaryPaneHeader();
        foreach (var (id, pane) in panes)
        {
            pane.SetActive(id == layout.ActivePaneId);
        }
    }

    private void ActivateWorkspacePane(Guid id)
    {
        if (closing) return;
        if (!paneState.TryActivate(screens.Visible, id, out var owner, out var current)) return;
        if (owner != displayedTab)
        {
            navigation.RestoredScreen = tabs.FindView(owner)?.IsRestored == true ? owner : null;
            navigation.Invalidate();
        }
        navigation.ViewChanged();
        search.Dismiss(false);
        MarkMainSnapshotDirty();
        Refresh();
        if (displayedTab == owner) ShowPaneLayout(current);
    }

    private void ClearRestoredSelection()
    {
        if (navigation.RestoredScreen is null) return;
        navigation.RestoredScreen = null;
        navigation.Invalidate();
        navigation.ViewChanged();
        search.Dismiss(false);
    }

    /// <summary>False when no screen was opened.</summary>
    private async Task<bool> NewTabAsync(string? shell = null) => await NewScreenAsync(shell, null) is not null;

    private async Task<SessionInfo?> NewScreenAsync(string? shell, string? folder)
    {
        if (closing || Phases.IsOpeningScreen || !controller.Connected || controller.Busy ||
            !AllowsAction(CapabilityRegistry.NewSession)) return null;
        shell ??= defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (shell is null) return null;
        if (!ShellSelection.CanStart(shell, controller.Shells))
        {
            Notify($"{ShellName(shell)} is unavailable. Choose a default shell in Settings.", NoticeSeverity.Warning);
            return null;
        }
        using var opening = Phases.Enter(WindowPhase.OpeningScreen, Refuse);
        if (opening is null) return null;
        SessionInfo? opened;
        RefreshScreenLaunchFeedback();
        try
        {
            tools.ReturnToTerminal();
            ClearRestoredSelection();
            opened = await CreateInPreferredDomainAsync(shell, folder);
        }
        finally
        {
            opening.Dispose();
            if (!closing) RefreshScreenLaunchFeedback();
        }
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
        return opened;
    }

    private async Task SelectAsync(Guid? id)
    {
        if (id is null || controller.Busy || !controller.Sessions.Any(s => s.Id == id)) return;
        tools.ReturnToTerminal();
        foreach (var view in tabs.Views.Where(tab => tab.IsRestored))
        {
            if (!layouts.TryGetValue(view.ViewId, out var saved)) continue;
            var existing = saved.Panes.FirstOrDefault(pane => pane.SessionId == id);
            if (existing is null || !TrySelectRestoredTab(view.ViewId)) continue;
            ActivateWorkspacePane(existing.PaneId);
            ActiveTerminal.Focus();
            return;
        }
        ClearRestoredSelection();
        foreach (var (tabId, layout) in layouts)
        {
            var leaf = layout.Panes.FirstOrDefault(pane => pane.PaneId != tabId && pane.SessionId == id);
            if (leaf is null || tabs.FindView(tabId) is not { IsRestored: false } owner) continue;
            if (tabId != displayedTab)
                await controller.AttachAsync(owner.SessionId, keepTabs: true);
            if (displayedTab == tabId) ActivateWorkspacePane(leaf.PaneId);
            if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
            return;
        }
        await controller.AttachAsync(id.Value, keepTabs: true);
        if (!closing && controller.Current?.Id == id) await controller.ClaimIfFreeAsync();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private async Task TakeAsync()
    {
        if (CanTakeControl) await ActiveController.TakeAsync();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private async Task SelectViewAsync(Guid? viewId)
    {
        tools.ReturnToTerminal();
        if (TrySelectRestoredTab(viewId)) return;
        if (tabs.FindView(viewId) is { } tab)
            await SelectAsync(tab.SessionId);
    }

    private Task CycleViewAsync(int direction)
    {
        var current = navigation.RestoredScreen ?? tabs.FindSession(selected)?.ViewId;
        var next = tabs.AdjacentView(current, direction)?.ViewId;
        if (next is null) return Task.CompletedTask;
        if (next != displayedTab) return SelectViewAsync(next);
        tools.ReturnToTerminal();
        return Task.CompletedTask;
    }

    private IEnumerable<WorkspaceCommand> ScreenCommands()
    {
        var active = displayedTab ?? Guid.Empty;
        var state = new CommandAvailability(displayedTab is not null && ActiveLayout is not null, false,
            !controller.Connected, controller.Busy || Phases.IsRearranging);
        var blocked = state.HasTerminal ? state.Host : CommandAvailability.NoTerminal;
        foreach (var command in ScreenMoveCommands(active)) yield return command.Blocked(blocked);
        var visible = WorkspaceScreenLayoutOperations.Leaves(screens.Root).ToHashSet();
        var current = ActiveLayout;
        var observed = false;
        if (displayedTab is not null && current is { Panes.Count: < WorkspaceLayout.MaximumPanes })
        {
            var generation = controller.Generation;
            foreach (var terminal in controller.Sessions.Where(entry => !entry.Exited &&
                layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == entry.Id))))
            {
                observed = true;
                var name = Services.Titles.For(terminal.Id, terminal.Shell);
                yield return new($"Show read-only copy below · {name}", "",
                    () => ObserveTerminalAsync(active, current.ActivePaneId, terminal.Id, generation),
                    "observe mirror terminal", PaletteCategory.Pane, $"{name} · {terminal.ProcessId}", blocked,
                    "terminal.observeBelow", terminal.Id, PerObject: true);
            }
        }
        if (!observed)
            yield return new("Show read-only copy below", "", () => Task.CompletedTask, "observe mirror terminal",
                PaletteCategory.Pane, "", blocked ??
                    (current is { Panes.Count: >= WorkspaceLayout.MaximumPanes } ? "No room"
                        : CommandAvailability.NoTerminal), "terminal.observeBelow");
        for (int i = 0; i < tabs.Views.Count && displayedTab is not null; i++)
        {
            var other = tabs.Views[i];
            if (visible.Contains(other.ViewId) || !layouts.ContainsKey(other.ViewId)) continue;
            var target = other.ViewId;
            yield return new WorkspaceCommand($"Show screen to the right · {ScreenTitle(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Horizontal), "split view",
                Id: "screen.showRight", TargetId: target, PerObject: true).Blocked(blocked);
            yield return new WorkspaceCommand($"Show screen below · {ScreenTitle(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Vertical), "split view",
                Id: "screen.showBelow", TargetId: target, PerObject: true).Blocked(blocked);
        }
        var single = blocked ?? (visible.Count > 1 ? null : CommandAvailability.OnlyOneScreen);
        yield return new WorkspaceCommand(screens.IsMaximized ? "Restore screen split" : "Maximize screen", "",
            () => ToggleScreenAsync(active), Id: "screen.toggleMaximize", TargetId: active).Blocked(single);
        yield return new WorkspaceCommand("Show only this screen", "", () =>
        {
            if (displayedTab != active) return Task.CompletedTask;
            screens.SetLayout(new WorkspaceScreenLeaf(active));
            RenderScreens();
            MarkMainSnapshotDirty();
            ActiveTerminal.Focus();
            return Task.CompletedTask;
        }, Id: "screen.showOnly", TargetId: active).Blocked(single);
    }

    private async Task ToggleScreenAsync(Guid active)
    {
        if (displayedTab != active) return;
        tools.ReturnToTerminal();
        if (screens.ToggleMaximize(active))
        {
            RenderScreens();
            ActiveTerminal.Focus();
        }
    }

    private async Task ObserveTerminalAsync(Guid active, Guid anchor, Guid id, Guid generation)
    {
        if (closing || Phases.IsRearranging || controller.Busy || active != displayedTab ||
            generation != controller.Generation || ActiveLayout?.ActivePaneId != anchor ||
            !layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == id))) return;
        using var phase = Phases.Enter(WindowPhase.Splitting, Refuse);
        if (phase is null) return;
        var leaf = new WorkspacePane(Guid.NewGuid(), id);
        WorkspacePaneView? staged = new(leaf, ActivateWorkspacePane, committedTheme, InputScopes)
            { ExpectedGeneration = generation };
        try
        {
            await staged.ConnectAsync();
            if (closing || active != displayedTab || controller.Generation != generation ||
                staged.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != id ||
                ActiveLayout is not { } current || current.ActivePaneId != anchor ||
                !layouts.Values.Any(layout => layout.Panes.Any(candidate => candidate.SessionId == id)) ||
                !current.TrySplit(anchor, leaf, Guid.NewGuid(), WorkspaceAxis.Vertical, 50, out var split))
            {
                if (!closing) Notify("Cannot show the selected terminal read-only.", NoticeSeverity.Failure);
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
        }
    }

    private async Task ShowScreenBesideAsync(Guid active, Guid target, WorkspaceSplitAxis axis)
    {
        if (closing || Phases.IsRearranging || controller.Busy || active != displayedTab ||
            tabs.FindView(target) is not { } other || !layouts.TryGetValue(target, out var layout) ||
            WorkspaceScreenLayoutOperations.Leaves(screens.Root).Contains(target))
        {
            if (!closing) Notify("The screen was not shown: the window was busy or changed. Try again.", NoticeSeverity.Warning);
            return;
        }
        using var phase = Phases.Enter(WindowPhase.Splitting, Refuse);
        if (phase is null) return;
        tools.ReturnToTerminal();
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
                staged = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme, InputScopes)
                    { ExpectedGeneration = generation };
                if (fontSizes.TryGetValue(target, out var size)) staged.SetFontSize(size, isOverride: true);
                await staged.ConnectAsync();
                if (closing || displayedTab != active || tabs.FindView(target) != other ||
                    controller.Generation != generation || layouts.GetValueOrDefault(target) != layout ||
                    staged.Controller.Current is not { Exited: false } attached || attached.Id != original.Id)
                {
                    if (!closing) Notify("Could not display the selected screen. Its original screen is unchanged.", NoticeSeverity.Failure);
                    return;
                }
                if (original.CanWrite && attached.Epoch == original.Epoch)
                    await staged.Controller.TakeAsync();
                if (closing || displayedTab != active || tabs.FindView(target) != other ||
                    controller.Generation != generation || layouts.GetValueOrDefault(target) != layout) return;
                panes.Add(target, staged);
                ConfigurePaneMenu(leaf, staged);
                staged.Controller.Changed += RefreshActivePane;
                var link = new WorkspaceSessionLink(generation, original.Id);
                restoredPaneBindings[target] = restoredPaneBindings.TryGetValue(target, out var kept)
                    ? kept with { Session = link } : new WorkspacePaneSnapshot(target, original.Shell, Session: link);
                tabs.KeepLayoutWithoutPrimary(target);
                staged = null;
            }
            if (!screens.ShowBeside(active, target, axis, 60)) return;
            navigation.Invalidate();
            Refresh();
            MarkMainSnapshotDirty();
            ActiveTerminal.Focus();
        }
        finally
        {
            if (staged is not null) await staged.DisposeAsync();
        }
    }
}
