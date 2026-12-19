using AL.Commands;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void ToggleOverview()
    {
        chromeState.RequestOverview(!sidebar.IsVisible);
        reflowSides();
        if (sidebar.IsVisible) FocusSessionOverview();
        else if (!alcPanel.IsVisible) RestoreWorkspaceFocus();
    }

    private void ToggleFullScreen()
    {
        WindowState = chromeState.ToggleFullScreen(WindowState);
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private void ClearRestoredSelection()
    {
        if (navigation.RestoredScreen is null) return;
        navigation.RestoredScreen = null;
        navigation.Invalidate();
        navigation.ViewChanged();
        search.Dismiss(false);
    }

    private async Task NewTabAsync(string? shell = null)
    {
        if (closing || !AllowsAction(CapabilityRegistry.NewSession) || !controller.Connected || controller.Busy) return;
        shell ??= defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (shell is null) return;
        if (!controller.Shells.Contains(shell))
        {
            controller.SetMessage($"{ShellName(shell)} is unavailable. Choose a default shell in Commands.");
            return;
        }
        tools.ReturnToTerminal();
        ClearRestoredSelection();
        await CreateInPreferredDomainAsync(shell);
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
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
        if (take.IsEnabled) await ActiveController.TakeAsync();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private async Task CloseTabAsync(bool terminate)
    {
        if (!terminate && navigation.RestoredScreen is { } restoredTab)
        {
            await CloseViewAsync(restoredTab, false);
            return;
        }
        if (ActivePane is { } pane && ActiveLayout is { } layout)
        {
            if (terminate)
            {
                var owner = pane.Controller;
                var capture = CaptureCommandTarget(ActiveViewId);
                if (owner.ActiveWriter is not { } target ||
                    !await ConfirmAsync("End terminal?", $"The shell (PID {owner.Current?.ProcessId}) and its child processes will be terminated.", "End terminal") ||
                    CommandBlocker(capture) is not null || ActivePane != pane || owner.ActiveWriter != target)
                    return;
                await owner.CloseAsync(target.Id, target.Epoch);
                if (owner.Current is { Exited: false }) return;
            }
            await RemovePaneAsync(layout.ActivePaneId);
            return;
        }
        if (navigation.RestoredScreen is { } restored && await TryCloseRestoredTabAsync(restored, terminate)) return;
        if (tabs.FindSession(controller.Current?.Id) is { } tab)
            await CloseViewAsync(tab.ViewId, terminate);
    }

    private async Task SelectViewAsync(Guid? viewId)
    {
        tools.ReturnToTerminal();
        if (TrySelectRestoredTab(viewId)) return;
        if (tabs.FindView(viewId) is { } tab)
            await SelectAsync(tab.SessionId);
    }

    private async Task CloseViewAsync(Guid viewId, bool terminate)
    {
        if (!terminate && !await CanDetachScreenAsync(viewId)) return;
        if (await TryCloseRestoredTabAsync(viewId, terminate)) return;
        if (!AllowsAction(terminate ? CapabilityRegistry.EndSession : CapabilityRegistry.DetachSession) ||
            controller.Busy || !controller.Connected || tabs.FindView(viewId) is not { } tab)
            return;
        var active = controller.Current?.Id == tab.SessionId;
        var fallback = tabs.AdjacentView(viewId, 1);
        if (terminate)
        {
            var capture = CaptureCommandTarget(ActiveViewId);
            if (!active || controller.ActiveWriter is not { } target ||
                !await ConfirmAsync("End terminal?",
                    $"The shell (PID {controller.Current?.ProcessId}) and its child processes will be terminated.", "End terminal") ||
                CommandBlocker(capture) is not null || controller.ActiveWriter != target)
                return;
            await controller.CloseAsync(target.Id, target.Epoch);
        }
        else await controller.DetachAsync(tab.SessionId);
        if (!controller.Connected || active && controller.Current is not null) return;
        var next = tabs.RemoveView(viewId);
        await DisposeTabPanesAsync(viewId);
        navigation.Invalidate();
        RefreshWorkspace(controller.Current);
        if (active) await SelectViewAsync(next?.ViewId ?? fallback?.ViewId);
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private Task CycleViewAsync(int direction)
    {
        if (tools.Opened.Count == 0)
            return SelectViewAsync(tabs.AdjacentView(navigation.RestoredScreen ?? tabs.FindSession(selected)?.ViewId, direction)?.ViewId);
        var sessions = tabs.Views.ToList();
        var count = sessions.Count + tools.Opened.Count;
        var index = tools.Current is { } name ? sessions.Count + tools.Opened.ToList().IndexOf(name)
            : sessions.FindIndex(tab => tab.ViewId == displayedTab);
        var next = (index + direction + count) % count;
        if (next < sessions.Count)
        {
            if (tools.IsVisible && displayedTab == sessions[next].ViewId)
            {
                tools.ReturnToTerminal();
                return Task.CompletedTask;
            }
            return SelectViewAsync(sessions[next].ViewId);
        }
        tools.Open(tools.Opened[next - sessions.Count]);
        return Task.CompletedTask;
    }

    private WorkspaceCloseTarget CloseTarget => new(tools.Current, displayedTab);

    private Task CloseCurrentAsync(WorkspaceCloseTarget target, Func<bool>? stillSelected = null)
    {
        if (target.Tool is { } tool)
        {
            if (tools.Current == tool) tools.Close(tool);
        }
        else if (target.Screen is Guid screen && displayedTab == screen &&
            (stillSelected is null || !tools.IsVisible && stillSelected()))
            return CloseViewAsync(screen, false);
        return Task.CompletedTask;
    }

    private async void WorkspaceKeyDown(object? sender, KeyEventArgs e)
    {
        if (AlDialogHost.For(this).IsOpen) return;
        if (e.Key == Key.Escape && CancelPaneDrag())
        {
            e.Handled = true;
            return;
        }
        var close = CloseTarget;
        var shortcuts = new WorkspaceShortcuts(search.IsVisible, alcPanel.IsVisible, palette.IsVisible,
            tools.IsVisible, narrow && inspectorDock.IsVisible, narrow && sidebar.IsVisible, close.Available);
        var overlay = shortcuts.Overlay(e.Key, e.KeyModifiers, IsAlcShortcut(e), IsPaletteShortcut(e));
        if (overlay is null)
        {
            e.Handled = true;
            if (!tools.IsVisible && MovePaneFocus(e)) return;
        }
        var shortcut = overlay ?? shortcuts.Workspace(e.Key, e.KeyModifiers);
        if (shortcut.Action == WorkspaceKeyAction.CommandsInput) { await alcPanel.HandleAsync(e); return; }
        if (shortcut.Action == WorkspaceKeyAction.PaletteInput) { await palette.HandleAsync(e); return; }

        e.Handled = shortcut.Handled;
        switch (shortcut.Action)
        {
            case WorkspaceKeyAction.DismissSearch: search.Dismiss(); break;
            case WorkspaceKeyAction.OpenSearch:
                if (ActiveController.Current is { } session)
                    search.Open(ActiveTerminal, $"{ShellName(session.Shell)} · {session.ProcessId}");
                break;
            case WorkspaceKeyAction.ToggleCommands:
                if (alcPanel.IsVisible) alcPanel.Dismiss();
                else OpenAlc();
                break;
            case WorkspaceKeyAction.TogglePalette: TogglePalette(); break;
            case WorkspaceKeyAction.Shell: await ExecuteShellAsync(shortcut.Shell); break;
            case WorkspaceKeyAction.HideInspector: SetInspector(false); break;
            case WorkspaceKeyAction.HideOverview: ToggleOverview(); break;
            case WorkspaceKeyAction.ReturnToTerminal: tools.ReturnToTerminal(); break;
            case WorkspaceKeyAction.CloseCurrent: await CloseCurrentAsync(close); break;
            case WorkspaceKeyAction.Next: await CycleViewAsync(1); break;
            case WorkspaceKeyAction.Previous: await CycleViewAsync(-1); break;
        }
    }

    private void TogglePalette()
    {
        if (palette.IsVisible) palette.Dismiss();
        else
        {
            search.Dismiss(false);
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            palette.Open(Commands());
        }
    }

    private bool CommandsAvailable => !closing && !AlDialogHost.For(this).IsOpen;

    private bool CanLaunch => controller.Connected && !controller.Busy && controller.Shells.Count > 0 &&
        AllowsAction(CapabilityRegistry.NewSession);

    private bool CanCreateWorkspace => !closing && !openingWorkspace && AllowsAction(CapabilityRegistry.NewSession);

    private Task ExecuteShellAsync(ShellAction action)
    {
        if (!CommandsAvailable) return Task.CompletedTask;
        switch (action)
        {
            case ShellAction.NewScreen when CanLaunch: return NewTabAsync();
            case ShellAction.NewSession when CanCreateWorkspace: return NewSessionAsync();
            case ShellAction.Overview: ToggleOverview(); break;
            case ShellAction.FullScreen: ToggleFullScreen(); break;
            case ShellAction.Inspector: SetInspector(!inspectorDock.IsVisible); break;
        }
        return Task.CompletedTask;
    }

    private CommandTarget CaptureCommandTarget(Guid? view) => new(ActiveController, view, navigation.Revision);

    private string? CommandBlocker(CommandTarget target) =>
        target.Blocker(ActiveController, ActiveViewId, navigation.Revision, closing);

    private Func<bool> CapturePaletteTarget(Guid? view)
    {
        var target = CaptureCommandTarget(view);
        return () => CommandsAvailable && CommandBlocker(target) is null;
    }

    private IEnumerable<WorkspaceCommand> Commands()
    {
        foreach (var command in AvailableCommands())
            yield return command.When(() => CommandsAvailable);
    }

    private IEnumerable<WorkspaceCommand> AvailableCommands()
    {
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var selectedView = ActiveViewId;
        var currentTarget = CapturePaletteTarget(selectedView);
        var selection = new SelectionPalette(selectedView, currentTarget, RunWorkspaceActionAsync);
        if (CanLaunch)
            yield return ShellBinding.Bind(ShellAction.NewScreen, ExecuteShellAsync,
                preferred is null ? "new tab" : $"new tab {ShellName(preferred)}");
        foreach (var action in SessionPalette.Catalog(ShowManagerAsync, OpenSessionCatalogAsync, RenameSessionAsync))
            yield return action;
        foreach (var action in WorkspacePalette.TabVisibility(sessionTabs.IsVisible, !screenTabsHidden,
            visible => sessionTabs.IsVisible = visible, visible => { screenTabsHidden = !visible; RefreshScreenRow(); }))
            yield return action;
        if (displayedTab is Guid selectedScreen && ActiveLayout is { } currentLayout)
        {
            foreach (var action in selection.Screen(selectedScreen, currentLayout.ActivePaneId, RenameNodeAsync,
                RecoverScreenCommand, CanRecoverScreen(selectedScreen) ? RecoverScreenAsync : null))
                yield return action;
        }
        if (CanCreateWorkspace) yield return ShellBinding.Bind(ShellAction.NewSession, ExecuteShellAsync);
        foreach (var action in ScreenCommands())
            yield return action.When(currentTarget);
        yield return ShellBinding.Bind(ShellAction.Overview, ExecuteShellAsync);
        yield return ShellBinding.Bind(ShellAction.FullScreen, ExecuteShellAsync);
        if (HasThemeCapability) yield return new("Change theme…", "", ChooseTheme);
        yield return new("Settings", "", OpenSettingsAsync);
        yield return new("Open Resources", "", () => { OpenWorkspaceTool("Resources"); return Task.CompletedTask; });
        yield return new("Resource manager…", "", OpenBudgetsAsync, "project budgets cpu limits");
        yield return ShellBinding.Bind(ShellAction.Inspector, ExecuteShellAsync);
        if (!tools.IsVisible && ActiveLayout is { } layout)
        {
            foreach (var action in PanePalette.Layout(layout.Panes.Count, ActivePane is null,
                SplitWorkspaceAsync, MovePrimaryPaneAsync, () => SwapWithNext(layout.ActivePaneId)))
                yield return action.When(() => !tools.IsVisible && ActiveLayout == layout && currentTarget());
        }
        yield return new("Open Commands", AlcShortcutText, () => { OpenAlc(); return Task.CompletedTask; });
        yield return new("Configure Commands and palette shortcuts", "", ChooseAlcShortcutsAsync);
        foreach (var action in selection.Inspect(
            selectedView is not null && ActionBlocker(CapabilityRegistry.InspectResources, selectedView) is null,
            !tools.IsVisible && controller.Current is not null && AllowsAction(CapabilityRegistry.SplitView)))
            yield return action;
        foreach (var action in WorkspacePalette.Recovery(SaveMainLayoutAsync, ShowSessionRecoveryAsync, EditRecoverySettingsAsync))
            yield return action;
        var canArchive = !tools.IsVisible && ActiveController.ActiveWriter is not null && ActiveController.Frame is { Alternate: false };
        foreach (var action in WorkspacePalette.Archives(canArchive ? () => selection.RunAsync(ArchiveTerminalAsync) : null,
            ViewArchiveAsync, DeleteArchiveAsync))
            yield return action;
        yield return new("Open saved workspace layout", "", OpenMainLayoutAsync);
        if (!isDiagnostic && controller.Current is { Exited: false } workspaceSession)
            yield return new("Open pane workspace", "", () =>
            {
                if (currentTarget() && controller.Current is { Exited: false } live && live.Id == workspaceSession.Id)
                    new PaneWorkspaceWindow(workspaceSession.Id, committedTheme, defaultShell, preferredDomain, Workspace).Show();
                return Task.CompletedTask;
            });
        if (!isDiagnostic)
            yield return new("New window", "", () =>
            {
                new TerminalWindow().Show();
                return Task.CompletedTask;
            });
        if (controller.Busy) yield break;
        if (selectedView is { } view && capabilities.Find(CapabilityRegistry.FontSize) is not null)
        {
            foreach (var action in PanePalette.FontSizes(size => { if (currentTarget()) SetAlcFontSize(view, size); }))
                yield return action;
        }
        yield return new("Manage external extensions", "", ChooseExtensionsAsync);
        foreach (var package in registeredExtensions)
            foreach (var capability in package.Registration.Capabilities)
                yield return new($"Inspect extension operation · {capability.Id}", "", ChooseExtensionsAsync);
        var host = new HostPalette(controller);
        if (!controller.Connected)
        {
            yield return host.Connect();
            yield break;
        }
        var options = SessionPalette.LaunchOptions(ChooseDefaultShellAsync, ChooseCliAsync, ReviewSavedToolAsync, ChooseDomainAsync);
        foreach (var action in host.LaunchOptions(options))
            yield return action;
        if (take.IsEnabled) yield return new("Take control", "", () => take.IsEnabled ? selection.RunAsync(TakeAsync) : Task.CompletedTask);
        var close = CloseTarget;
        if (close.Command(() => CloseCurrentAsync(close, currentTarget)) is { } command)
            yield return command;
        foreach (var action in host.Terminals(preferred, id => SelectAsync(id), NewTabAsync, () => CanLaunch))
            yield return action;
        if (!tools.IsVisible && ActionBlocker(CapabilityRegistry.EndSession, selectedView) is null)
            yield return selection.End(() => !tools.IsVisible);
    }
}
