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
            pane => panes.GetValueOrDefault(pane.PaneId) as Control ?? new Border(),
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
            if (workspaceSurface.Child != emptySurface)
            {
                ClearScreens();
                workspaceSurface.Child = emptySurface;
            }
            return;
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
        RefreshPaneNames();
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
            navigation.SelectedScreen = owner;
            navigation.Invalidate();
        }
        navigation.ViewChanged();
        search.Dismiss(false);
        MarkMainSnapshotDirty();
        Refresh();
        if (displayedTab == owner) ShowPaneLayout(current);
    }

    /// <summary>False when no screen was opened.</summary>
    private async Task<bool> NewTabAsync(string? shell = null) => await NewScreenAsync(shell, null) is not null;

    internal async Task<SessionInfo?> NewScreenAsync(string? shell, string? folder)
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
        return await OpenScreenAsync(PaneStart.Shell(shell, preferredDomain, Shells, folder, StartingGrid));
    }

    /// <summary>Shows the pane of the terminal, or a new screen for one that no pane has.</summary>
    internal async Task SelectAsync(Guid? id)
    {
        if (controller.Busy || controller.Sessions.FirstOrDefault(entry => entry.Id == id) is not { } listed) return;
        tools.ReturnToTerminal();
        if (!ShowPaneOf(listed.Id)) await OpenScreenAsync(PaneStart.Existing(listed));
    }

    // The pane that types into the terminal comes before a read-only copy of it.
    private bool ShowPaneOf(Guid session)
    {
        var (screen, pane) = tabs.Views
            .SelectMany(tab => layouts.GetValueOrDefault(tab.ViewId)?.Panes ?? [],
                (tab, leaf) => (Screen: tab.ViewId, Pane: leaf))
            .Where(shown => shown.Pane.SessionId == session)
            .OrderByDescending(shown => panes.GetValueOrDefault(shown.Pane.PaneId)?.Controller.CanWrite == true)
            .FirstOrDefault();
        if (pane is null || !TrySelectScreen(screen)) return false;
        ActivateWorkspacePane(pane.PaneId);
        ActiveTerminal.Focus();
        return true;
    }

    private async Task TakeAsync()
    {
        if (CanTakeControl) await ActiveController.TakeAsync();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private Task SelectViewAsync(Guid? viewId)
    {
        tools.ReturnToTerminal();
        TrySelectScreen(viewId);
        return Task.CompletedTask;
    }

    private Task CycleViewAsync(int direction)
    {
        var next = tabs.AdjacentView(navigation.SelectedScreen, direction)?.ViewId;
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
        Pane? staged = new(leaf, ActivateWorkspacePane, committedTheme, InputScopes, PaneAgents.Of(Services))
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
                if (!closing) Notify(staged.Refusal ?? "Cannot show the selected terminal read-only.", NoticeSeverity.Failure);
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

    private Task ShowScreenBesideAsync(Guid active, Guid target, WorkspaceSplitAxis axis)
    {
        if (closing || Phases.IsRearranging || controller.Busy || active != displayedTab ||
            !layouts.ContainsKey(target) || WorkspaceScreenLayoutOperations.Leaves(screens.Root).Contains(target))
        {
            if (!closing) Notify("The screen was not shown: the window was busy or changed. Try again.", NoticeSeverity.Warning);
            return Task.CompletedTask;
        }
        using var phase = Phases.Enter(WindowPhase.Splitting, Refuse);
        if (phase is null) return Task.CompletedTask;
        tools.ReturnToTerminal();
        if (!screens.ShowBeside(active, target, axis, 60)) return Task.CompletedTask;
        navigation.Invalidate();
        Refresh();
        MarkMainSnapshotDirty();
        ActiveTerminal.Focus();
        return Task.CompletedTask;
    }
}
