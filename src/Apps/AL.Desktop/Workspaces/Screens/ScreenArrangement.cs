using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Commands for combining and maximizing screens already present in this window.</summary>
internal sealed class ScreenArrangement(IPanes panes, ScreenLayoutState screens, WorkspaceTabs tabs,
    SessionController host, WindowPhases phases, WindowNavigationState navigation, ScreenNames names,
    AgentPaneTitle titles, INotices notices, ILayoutSaver save, IRedraw redraw, INavigator navigator,
    IActivePane currentPane, ScreenSurface surface, PaneObserver observers,
    Func<Guid, IEnumerable<WorkspaceCommand>> moves)
{
    internal IEnumerable<WorkspaceCommand> ScreenCommands()
    {
        var active = panes.DisplayedScreen ?? Guid.Empty;
        var state = new CommandAvailability(panes.DisplayedScreen is not null && panes.ActiveLayout is not null, false,
            !host.Connected, host.Busy || phases.IsRearranging);
        var blocked = state.HasTerminal ? state.Host : CommandAvailability.NoTerminal;
        foreach (var command in moves(active)) yield return command.Blocked(blocked);
        var visible = WorkspaceScreenLayoutOperations.Leaves(screens.Root).ToHashSet();
        var current = panes.ActiveLayout;
        var observed = false;
        if (panes.DisplayedScreen is not null && current is { Panes.Count: < WorkspaceLayout.MaximumPanes })
        {
            var generation = host.Generation;
            foreach (var terminal in host.Sessions.Where(entry => !entry.Exited &&
                panes.Layouts.Values.Any(layout => layout.Panes.Any(leaf => leaf.SessionId == entry.Id))))
            {
                observed = true;
                var name = titles.For(terminal.Id, terminal.Shell);
                yield return new($"Show read-only copy below · {name}", "",
                    () => observers.ObserveTerminalAsync(active, current.ActivePaneId, terminal.Id, generation),
                    "observe mirror terminal", PaletteCategory.Pane, $"{name} · {terminal.ProcessId}", blocked,
                    "terminal.observeBelow", terminal.Id, PerObject: true);
            }
        }
        if (!observed)
            yield return new("Show read-only copy below", "", () => Task.CompletedTask, "observe mirror terminal",
                PaletteCategory.Pane, "", blocked ??
                    (current is { Panes.Count: >= WorkspaceLayout.MaximumPanes } ? "No room"
                        : CommandAvailability.NoTerminal), "terminal.observeBelow");
        for (int i = 0; i < tabs.Views.Count && panes.DisplayedScreen is not null; i++)
        {
            var other = tabs.Views[i];
            if (visible.Contains(other.ViewId) || !panes.Layouts.ContainsKey(other.ViewId)) continue;
            var target = other.ViewId;
            yield return new WorkspaceCommand($"Show screen to the right · {names.Title(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Horizontal), "split view",
                Id: "screen.showRight", TargetId: target, PerObject: true).Blocked(blocked);
            yield return new WorkspaceCommand($"Show screen below · {names.Title(target, i)}", "",
                () => ShowScreenBesideAsync(active, target, WorkspaceSplitAxis.Vertical), "split view",
                Id: "screen.showBelow", TargetId: target, PerObject: true).Blocked(blocked);
        }
        var single = blocked ?? (visible.Count > 1 ? null : CommandAvailability.OnlyOneScreen);
        yield return new WorkspaceCommand(screens.IsMaximized ? "Restore screen split" : "Maximize screen", "",
            () => ToggleScreenAsync(active), Id: "screen.toggleMaximize", TargetId: active).Blocked(single);
        yield return new WorkspaceCommand("Show only this screen", "", () =>
        {
            if (panes.DisplayedScreen != active) return Task.CompletedTask;
            screens.SetLayout(new WorkspaceScreenLeaf(active));
            surface.RenderScreens();
            save.Changed();
            currentPane.Terminal.Focus();
            return Task.CompletedTask;
        }, Id: "screen.showOnly", TargetId: active).Blocked(single);
    }

    private Task ToggleScreenAsync(Guid active)
    {
        if (panes.DisplayedScreen != active) return Task.CompletedTask;
        navigator.LeavePage();
        if (screens.ToggleMaximize(active))
        {
            surface.RenderScreens();
            currentPane.Terminal.Focus();
        }
        return Task.CompletedTask;
    }

    private Task ShowScreenBesideAsync(Guid active, Guid target, WorkspaceSplitAxis axis)
    {
        if (phases.IsClosing || phases.IsRearranging || host.Busy || active != panes.DisplayedScreen ||
            !panes.Layouts.ContainsKey(target) || WorkspaceScreenLayoutOperations.Leaves(screens.Root).Contains(target))
        {
            if (!phases.IsClosing) notices.Post("The screen was not shown: the window was busy or changed. Try again.", NoticeSeverity.Warning);
            return Task.CompletedTask;
        }
        using var phase = phases.Enter(WindowPhase.Splitting, notices.Refuse);
        if (phase is null) return Task.CompletedTask;
        navigator.LeavePage();
        if (!screens.ShowBeside(active, target, axis, 60)) return Task.CompletedTask;
        navigation.Invalidate();
        redraw.Window();
        save.Changed();
        currentPane.Terminal.Focus();
        return Task.CompletedTask;
    }
}
