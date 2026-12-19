using Avalonia.Controls;
using AL.Commands;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WindowState previousState;

    private void ToggleOverview()
    {
        overviewRequested = !sidebar.IsVisible;
        preferInspector = !overviewRequested;
        reflowSides();
        if (sidebar.IsVisible) FocusSessionOverview();
        else if (!alcPanel.IsVisible) RestoreWorkspaceFocus();
    }

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen) WindowState = previousState;
        else
        {
            previousState = WindowState;
            WindowState = WindowState.FullScreen;
        }
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private void ClearRestoredSelection()
    {
        if (restoredTabSelection is null) return;
        restoredTabSelection = null;
        entries = null;
        activeViewRevision++;
        search.Dismiss(false);
    }

    private async Task NewTabAsync(string? shell = null)
    {
        if (!AllowsAction(CapabilityRegistry.NewSession) || !controller.Connected || controller.Busy) return;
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
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private async Task TakeAsync()
    {
        if (take.IsEnabled) await ActiveController.TakeAsync();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private async Task CloseTabAsync(bool terminate)
    {
        if (!terminate && restoredTabSelection is { } restoredTab)
        {
            await CloseViewAsync(restoredTab, false);
            return;
        }
        if (ActivePane is { } pane && ActiveLayout is { } layout)
        {
            if (terminate)
            {
                var owner = pane.Controller;
                if (owner.ActiveWriter is not { } target ||
                    !await ConfirmAsync("End terminal?", $"The shell (PID {owner.Current?.ProcessId}) and its child processes will be terminated.", "End terminal") ||
                    ActivePane != pane || owner.ActiveWriter != target)
                    return;
                await owner.CloseAsync(target.Id, target.Epoch);
                if (owner.Current is { Exited: false }) return;
            }
            await RemovePaneAsync(layout.ActivePaneId);
            return;
        }
        if (restoredTabSelection is { } restored && await TryCloseRestoredTabAsync(restored, terminate)) return;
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
            if (!active || controller.ActiveWriter is not { } target ||
                !await ConfirmAsync("End terminal?",
                    $"The shell (PID {controller.Current?.ProcessId}) and its child processes will be terminated.", "End terminal") ||
                controller.ActiveWriter != target)
                return;
            await controller.CloseAsync(target.Id, target.Epoch);
        }
        else await controller.DetachAsync(tab.SessionId);
        if (!controller.Connected || active && controller.Current is not null) return;
        var next = tabs.RemoveView(viewId);
        await DisposeTabPanesAsync(viewId);
        entries = null;
        RefreshWorkspace(controller.Current);
        if (active) await SelectViewAsync(next?.ViewId ?? fallback?.ViewId);
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private Task CycleViewAsync(int direction)
    {
        if (tools.Opened.Count == 0)
            return SelectViewAsync(tabs.AdjacentView(restoredTabSelection ?? tabs.FindSession(selected)?.ViewId, direction)?.ViewId);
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

    private async void WorkspaceKeyDown(object? sender, KeyEventArgs e)
    {
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        if (e.Key == Key.Escape && CancelPaneDrag())
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && e.KeyModifiers == chord)
        {
            e.Handled = true;
            if (search.IsVisible) search.Dismiss();
            else if (!tools.IsVisible && !alcPanel.IsVisible && !palette.IsVisible && ActiveController.Current is { } session)
                search.Open(ActiveTerminal, $"{ShellName(session.Shell)} · {session.ProcessId}");
            return;
        }
        if (search.IsVisible && e.Key == Key.Escape)
        {
            e.Handled = true;
            search.Dismiss();
            return;
        }
        if (IsAlcShortcut(e))
        {
            e.Handled = true;
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            else OpenAlc();
            return;
        }
        if (alcPanel.IsVisible)
        {
            await alcPanel.HandleAsync(e);
            return;
        }
        if (IsPaletteShortcut(e))
        {
            e.Handled = true;
            TogglePalette();
            return;
        }
        if (palette.IsVisible)
        {
            await palette.HandleAsync(e);
            return;
        }
        e.Handled = true;
        if (!tools.IsVisible && MovePaneFocus(e)) return;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.F11, KeyModifiers.None): ToggleFullScreen(); break;
            case (Key.O, chord): ToggleOverview(); break;
            case (Key.I, chord): SetInspector(!inspectorDock.IsVisible); break;
            case (Key.Escape, KeyModifiers.None) when narrow && inspectorDock.IsVisible: SetInspector(false); break;
            case (Key.Escape, KeyModifiers.None) when narrow && sidebar.IsVisible: ToggleOverview(); break;
            case (Key.Escape, KeyModifiers.None) when tools.IsVisible: tools.ReturnToTerminal(); break;
            case (Key.W, chord) when tools.Current is { } tool: tools.Close(tool); break;
            case (Key.T, chord): await NewTabAsync(); break;
            case (Key.W, chord) when displayedTab is Guid screen: await CloseViewAsync(screen, false); break;
            case (Key.Tab, KeyModifiers.Control): await CycleViewAsync(1); break;
            case (Key.Tab, chord): await CycleViewAsync(-1); break;
            default: e.Handled = false; break;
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

    private IEnumerable<WorkspaceCommand> Commands()
    {
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (add.IsEnabled)
            yield return new("New screen", "Ctrl+Shift+T", () => NewTabAsync(),
                preferred is null ? "new tab" : $"new tab {ShellName(preferred)}");
        yield return new("Session Manager", "", ShowManagerAsync, "hosts reopen startup previous terminals");
        yield return new("Browse sessions", "", OpenSessionCatalogAsync);
        yield return new("Rename session…", "", RenameSessionAsync);
        yield return new(sessionTabs.IsVisible ? "Hide session tabs" : "Show session tabs", "", () =>
        {
            sessionTabs.IsVisible = !sessionTabs.IsVisible;
            return Task.CompletedTask;
        });
        yield return new(screenTabsHidden ? "Show screen tabs" : "Hide screen tabs", "", () =>
        {
            screenTabsHidden = !screenTabsHidden;
            RefreshScreenRow();
            return Task.CompletedTask;
        });
        if (displayedTab is Guid selectedScreen && ActiveLayout is { } currentLayout)
        {
            yield return new("Rename screen…", "", () => RenameNodeAsync(selectedScreen, null));
            yield return new("Rename terminal…", "", () => RenameNodeAsync(selectedScreen, currentLayout.ActivePaneId));
            if (CanRecoverScreen(selectedScreen))
                yield return new(RecoverScreenCommand, "", () => RecoverScreenAsync(selectedScreen), "restart recovery missing terminals");
        }
        if (add.IsEnabled) yield return new("New session…", "", NewSessionAsync);
        foreach (var action in ScreenCommands()) yield return action;
        yield return new("Toggle session overview", "Ctrl+Shift+O", () => { ToggleOverview(); return Task.CompletedTask; });
        yield return new("Toggle full screen", "F11", () => { ToggleFullScreen(); return Task.CompletedTask; });
        if (HasThemeCapability) yield return new("Change theme…", "", ChooseTheme);
        yield return new("Settings", "", OpenSettingsAsync);
        yield return new("Open Resources", "", () => { OpenWorkspaceTool("Resources"); return Task.CompletedTask; });
        yield return new("Resource manager…", "", OpenBudgetsAsync, "project budgets cpu limits");
        yield return new("Toggle session details", "Ctrl+Shift+I", () =>
        {
            SetInspector(!inspectorDock.IsVisible);
            return Task.CompletedTask;
        });
        if (!tools.IsVisible && ActiveLayout is not null)
        {
            yield return new("Split right", "", () => SplitWorkspaceAsync(WorkspaceAxis.Horizontal));
            yield return new("Split down", "", () => SplitWorkspaceAsync(WorkspaceAxis.Vertical));
            if (ActivePane is null)
            {
                if (ActiveLayout.Panes.Count > 1)
                    yield return new("Move active pane to new screen", "", () => MovePrimaryPaneAsync(false));
                yield return new("Move active pane to new window", "", () => MovePrimaryPaneAsync(true));
            }
            yield return new("Swap active pane with next", "", () =>
            {
                if (ActiveLayout is { } layout) SwapWithNext(layout.ActivePaneId);
                return Task.CompletedTask;
            });
        }
        yield return new("Open Commands", AlcShortcutText, () => { OpenAlc(); return Task.CompletedTask; });
        yield return new("Configure Commands and palette shortcuts", "", ChooseAlcShortcutsAsync);
        var selectedView = ActiveViewId;
        if (selectedView is not null && ActionBlocker(CapabilityRegistry.InspectResources, selectedView) is null)
            yield return new("Inspect session resources", "",
                () => RunWorkspaceActionAsync(CapabilityRegistry.InspectResources, selectedView));
        if (!tools.IsVisible && controller.Current is not null && AllowsAction(CapabilityRegistry.SplitView))
            yield return new("Toggle read-only split", "", () => RunWorkspaceActionAsync(CapabilityRegistry.SplitView, selectedView));
        yield return new("Save layout", "", SaveMainLayoutAsync);
        yield return new("Session recovery…", "", ShowSessionRecoveryAsync, "restore host history");
        yield return new("Session recovery settings…", "", EditRecoverySettingsAsync, "folder restart resume");
        if (!tools.IsVisible && ActiveController.ActiveWriter is not null && ActiveController.Frame is { Alternate: false })
            yield return new("Archive terminal text…", "", ArchiveTerminalAsync, "history save scrollback");
        yield return new("View archived terminal text", "", ViewArchiveAsync, "history read scrollback");
        yield return new("Delete archived terminal text…", "", DeleteArchiveAsync, "history remove scrollback");
        yield return new("Open saved workspace layout", "", OpenMainLayoutAsync);
        if (!isDiagnostic && controller.Current is { Exited: false } workspaceSession)
            yield return new("Open pane workspace", "", () =>
            {
                if (controller.Current?.Id == workspaceSession.Id)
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
        if (ActiveViewId is { } view && capabilities.Find(CapabilityRegistry.FontSize) is not null)
        {
            foreach (var size in new[] { 12, 14, 16, 18, 20 })
                yield return new($"Font size · {size} DIP", "", () =>
                {
                    if (ActiveViewId == view) SetAlcFontSize(view, size);
                    return Task.CompletedTask;
                });
        }
        yield return new("Manage external extensions", "", ChooseExtensionsAsync);
        foreach (var package in registeredExtensions)
            foreach (var capability in package.Registration.Capabilities)
                yield return new($"Inspect extension operation · {capability.Id}", "", ChooseExtensionsAsync);
        if (!controller.Connected) { yield return new("Connect", "", controller.StartAsync); yield break; }
        yield return new("Choose default shell…", "", ChooseDefaultShellAsync);
        yield return new("Discover command-line tools", "", ChooseCliAsync);
        yield return new("Review saved tool…", "", ReviewSavedToolAsync, "resume conversation codex claude ssh");
        yield return new("Choose admission domain…", "", ChooseDomainAsync);
        if (take.IsEnabled) yield return new("Take control", "", TakeAsync);
        if (tools.Current is { } tool) yield return new($"Close {tool}", "Ctrl+Shift+W", () => { tools.Close(tool); return Task.CompletedTask; });
        else if (displayedTab is Guid screen) yield return new("Detach screen", "Ctrl+Shift+W", () => CloseViewAsync(screen, false), "detach tab");
        foreach (var item in controller.Sessions)
            yield return new($"Switch to {ShellName(item.Shell)} · {item.ProcessId}", "", () => SelectAsync(item.Id));
        foreach (var shell in controller.Shells.Where(shell => shell != preferred))
            yield return new($"Open profile · {ShellName(shell)}", "", () => NewTabAsync(shell), $"new tab {ShellName(shell)}");
        if (!tools.IsVisible && controller.Connected && !controller.Busy && ActiveController.CanWrite) yield return new("End terminal…", "",
            () => RunWorkspaceActionAsync(CapabilityRegistry.EndSession, selectedView), "end session");
    }
}
