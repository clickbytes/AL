using AL.Commands;
using AL.FailureLog;
using AL.Session.Contracts;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void ToggleOverview()
    {
        if (tools.IsVisible) return;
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

    /// <summary>False when no screen was opened.</summary>
    private async Task<bool> NewTabAsync(string? shell = null)
    {
        if (closing || openingScreen || !AllowsAction(CapabilityRegistry.NewSession) || !controller.Connected || controller.Busy) return false;
        shell ??= defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (shell is null) return false;
        if (!ShellSelection.CanStart(shell, controller.Shells))
        {
            Notify($"{ShellName(shell)} is unavailable. Choose a default shell in Settings.", NoticeSeverity.Warning);
            return false;
        }
        openingScreen = true;
        bool opened;
        RefreshScreenLaunchFeedback();
        try
        {
            tools.ReturnToTerminal();
            ClearRestoredSelection();
            opened = await CreateInPreferredDomainAsync(shell) is not null;
        }
        finally
        {
            openingScreen = false;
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

    /// <summary>False when nothing was detached or ended.</summary>
    private async Task<bool> CloseTabAsync(bool terminate)
    {
        if (!terminate && navigation.RestoredScreen is { } restoredTab)
            return await CloseViewAsync(restoredTab, false);
        if (ActivePane is { } pane && ActiveLayout is { } layout)
        {
            if (terminate)
            {
                var owner = pane.Controller;
                var capture = CaptureCommandTarget(ActiveViewId);
                if (owner.ActiveWriter is not { } target ||
                    !await ConfirmAsync("End terminal?", $"The shell (PID {owner.Current?.ProcessId}) and its child processes will be terminated.", "End terminal", ConfirmationKind.Destructive, WorkspaceIcon.Stop) ||
                    CommandBlocker(capture) is not null || ActivePane != pane || owner.ActiveWriter != target)
                    return false;
                await owner.CloseAsync(target.Id, target.Epoch);
                if (owner.Current is { Exited: false }) return false;
            }
            return await RemovePaneAsync(layout.ActivePaneId);
        }
        if (navigation.RestoredScreen is { } restored && await TryCloseRestoredTabAsync(restored, terminate)) return true;
        return tabs.FindSession(controller.Current?.Id) is { } tab && await CloseViewAsync(tab.ViewId, terminate);
    }

    private async Task SelectViewAsync(Guid? viewId)
    {
        tools.ReturnToTerminal();
        if (TrySelectRestoredTab(viewId)) return;
        if (tabs.FindView(viewId) is { } tab)
            await SelectAsync(tab.SessionId);
    }

    private async Task<bool> CloseViewAsync(Guid viewId, bool terminate)
    {
        if (!terminate && !await CanDetachScreenAsync(viewId)) return false;
        if (await TryCloseRestoredTabAsync(viewId, terminate)) return true;
        if (!AllowsAction(terminate ? CapabilityRegistry.EndSession : CapabilityRegistry.DetachSession) ||
            controller.Busy || !controller.Connected || tabs.FindView(viewId) is not { } tab)
            return false;
        var active = controller.Current?.Id == tab.SessionId;
        var fallback = tabs.AdjacentView(viewId, 1);
        if (terminate)
        {
            var capture = CaptureCommandTarget(ActiveViewId);
            if (!active || controller.ActiveWriter is not { } target ||
                !await ConfirmAsync("End terminal?",
                    $"The shell (PID {controller.Current?.ProcessId}) and its child processes will be terminated.", "End terminal", ConfirmationKind.Destructive, WorkspaceIcon.Stop) ||
                CommandBlocker(capture) is not null || controller.ActiveWriter != target)
                return false;
            await controller.CloseAsync(target.Id, target.Epoch);
        }
        else await controller.DetachAsync(tab.SessionId);
        if (!controller.Connected || active && controller.Current is not null) return false;
        var next = tabs.RemoveView(viewId);
        await DisposeTabPanesAsync(viewId);
        navigation.Invalidate();
        RefreshWorkspace(controller.Current);
        if (active) await SelectViewAsync(next?.ViewId ?? fallback?.ViewId);
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
        return true;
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

    private void WorkspaceKeyDown(object? sender, KeyEventArgs e) =>
        _ = UiCommand.RunAsync(() => HandleWorkspaceKeyAsync(e), "Handle workspace shortcut");

    private async Task HandleWorkspaceKeyAsync(KeyEventArgs e)
    {
        if (AlDialogHost.For(this).IsOpen) return;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None &&
            tools.Current == "Settings" && !palette.IsVisible && !alcPanel.IsVisible &&
            settingsView?.TryClearSearch() == true)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None &&
            tools.Current == AgentHistoryPage && !palette.IsVisible && !alcPanel.IsVisible &&
            agentHistory.TryClearSearch())
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.H && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            e.Handled = true;
            ToggleAlHome();
            return;
        }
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
            if (await TryPaneShortcut(e)) return;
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

    private string? LaunchBlocker => !controller.Connected ? "Connect to the session host first."
        : openingScreen || controller.Busy ? "Wait for the current host operation to finish."
        : controller.Shells.Count == 0 ? "No shell is available on this host."
        : !AllowsAction(CapabilityRegistry.NewSession) ? "Session creation is unavailable."
        : null;

    private bool CanLaunch => LaunchBlocker is null;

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
            case ShellAction.Inspector when !tools.IsVisible: SetInspector(!inspectorDock.IsVisible); break;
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
            yield return WithPaneShortcut(command).When(() => CommandsAvailable);
        foreach (var command in DevCommands())
            yield return command.When(() => CommandsAvailable);
    }

    private IEnumerable<WorkspaceCommand> AvailableCommands()
    {
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var selectedView = ActiveViewId;
        var currentTarget = CapturePaletteTarget(selectedView);
        var selection = new SelectionPalette(selectedView, currentTarget, RunWorkspaceActionAsync);
        var sessionLabel = PaletteSessionLabel();
        var terminal = ActiveController.Current;
        var terminalLabel = terminal is null ? "" : $"{ShellName(terminal.Shell)} · PID {terminal.ProcessId}";
        foreach (var navigationCommand in PaletteNavigationCommands()) yield return navigationCommand;
        foreach (var connection in ConnectionCommands()) yield return connection;
        foreach (var action in TerminalTextCommands()) yield return action;
        yield return NextWaitingAgentCommand();
        yield return ShellBinding.Bind(ShellAction.NewScreen, ExecuteShellAsync,
            preferred is null ? "new tab" : $"new tab {ShellChoiceName(preferred)}") with
        {
            Category = PaletteCategory.Screen, Target = sessionLabel, TargetId = Workspace.Id,
            Id = "screen.new", UnavailableReason = LaunchBlocker
        };
        foreach (var action in SessionPalette.Catalog(OpenSessionCatalogAsync, RenameSessionAsync))
            yield return action.Id == "session.rename" ? action with { Target = sessionLabel } : action;
        foreach (var action in WorkspacePalette.TabVisibility(sessionTabs.IsVisible,
            visible => sessionTabs.IsVisible = visible))
            yield return action;
        if (displayedTab is Guid selectedScreen && ActiveLayout is { } currentLayout)
        {
            var screenLabel = PaletteScreenLabel(selectedScreen);
            var paneLabel = $"{screenLabel} / {PalettePaneLabel(selectedScreen, currentLayout.ActivePaneId)}";
            foreach (var action in selection.Screen(selectedScreen, currentLayout.ActivePaneId, RenameNodeAsync,
                RecoverScreenCommand, CanRecoverScreen(selectedScreen) ? RecoverScreenAsync : null, screenLabel, paneLabel))
                yield return action;
            if (!tools.IsVisible)
            {
                var pane = currentLayout.ActivePaneId;
                var unavailable = currentLayout.Panes.Count <= 1
                    ? "Use Detach screen for its only pane."
                    : !panes.ContainsKey(pane) ? "Select an attached pane first." : null;
                yield return new WorkspaceCommand("Detach pane", "", () => RemovePaneAsync(pane, selectedScreen),
                    "close panel", PaletteCategory.Pane, paneLabel, unavailable, "pane.detach", pane)
                    .When(() => !tools.IsVisible && ActiveLayout == currentLayout && currentTarget());
            }
        }
        if (CanCreateWorkspace) yield return ShellBinding.Bind(ShellAction.NewSession, ExecuteShellAsync) with { Category = PaletteCategory.Session, Id = "session.new" };
        var contributedTarget = CaptureCommandTarget(selectedView);
        foreach (var action in Contributed.Palette(selectedView,
            () => CommandsAvailable ? CommandBlocker(contributedTarget) : ContributedCommands.Unavailable,
            ShowCommandResult))
            yield return action;
        foreach (var action in ScreenCommands())
        {
            var screenAction = action.Target.Length == 0
                ? action with { Category = PaletteCategory.Screen, Target = displayedTab is Guid screen ? PaletteScreenLabel(screen) : "" }
                : action;
            yield return screenAction.When(currentTarget);
        }
        yield return ShellBinding.Bind(ShellAction.Overview, ExecuteShellAsync);
        yield return ShellBinding.Bind(ShellAction.FullScreen, ExecuteShellAsync);
        var themeTarget = SettingsFieldCatalog.Catalog.Single(entry => entry.Target.FieldId == "appearance.theme").Target;
        if (HasThemeCapability) yield return new("Change theme…", "", () => OpenSettingsTargetAsync(themeTarget),
            "appearance color palette", PaletteCategory.App, Id: "settings.theme");
        if (HasThemeCapability) yield return new("Theme for this window…", "", ChooseTheme,
            "appearance color palette own", PaletteCategory.Window, Id: "theme.window");
        yield return new("Settings", "", async () => { await OpenSettingsAsync(); });
        foreach (var action in SettingsFieldCommands()) yield return action;
        foreach (var projectCommand in ProjectCommands()) yield return projectCommand;
        foreach (var action in WorkspacePalette.Resources(
            () => OpenWorkspaceToolAsync("Resources"), OpenBudgetsAsync))
            yield return action;
        yield return ShellBinding.Bind(ShellAction.Inspector, ExecuteShellAsync);
        if (!tools.IsVisible && ActiveLayout is { } layout)
        {
            var paneId = layout.ActivePaneId;
            foreach (var action in PanePalette.Navigation(paneId, layout,
                direction => FocusPaneDirectionAsync(layout, paneId, direction),
                () => TogglePaneZoomAsync(layout, paneId), () => EqualizePaneSplitsAsync(layout, paneId)))
                yield return (action with { Target = displayedTab is Guid targetView ? $"{PaletteScreenLabel(targetView)} / {PalettePaneLabel(targetView, paneId)}" : "" })
                    .When(() => !tools.IsVisible && ActiveLayout == layout && currentTarget());
            foreach (var action in PanePalette.Layout(layout.Panes.Count, ActivePane is null,
                SplitWorkspaceAsync, MovePrimaryPaneAsync, () => SwapWithNext(layout.ActivePaneId)))
                yield return (action with { TargetId = layout.ActivePaneId, Target = displayedTab is Guid screen ? $"{PaletteScreenLabel(screen)} / {PalettePaneLabel(screen, layout.ActivePaneId)}" : "" })
                    .When(() => !tools.IsVisible && ActiveLayout == layout && currentTarget());
        }
        yield return new(CommandsPanel.ConsoleName, AlcShortcutText, () => { OpenAlc(); return Task.CompletedTask; },
            Aliases: "commands");
        var shortcutsTarget = SettingsFieldCatalog.Catalog.Single(entry => entry.Target.FieldId == "keyboard.shortcuts").Target;
        yield return new("Change keyboard shortcuts…", "", () => OpenSettingsTargetAsync(shortcutsTarget),
            Aliases: "configure commands palette key bindings");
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
        yield return new("Open saved workspace layout", "", OpenMainLayoutAsync, "restore resume saved layout", PaletteCategory.Session);
        yield return new("Delete saved layout…", "", () => OpenSavedDeletionAsync(session: false),
            "remove snapshot", PaletteCategory.Session, sessionLabel, Id: "layout.delete");
        yield return new("Delete saved session…", "", () => OpenSavedDeletionAsync(session: true),
            "remove workspace", PaletteCategory.Session, Id: "session.delete");
        if (!isDiagnostic && controller.Current is { Exited: false } workspaceSession)
            yield return new("Open pane workspace", "", () =>
            {
                if (currentTarget() && controller.Current is { Exited: false } live && live.Id == workspaceSession.Id)
                {
                    if (WorkspaceWindowLimit.Refusal(Workspace) is { } refusal) Notify(refusal, NoticeSeverity.Warning);
                    else new PaneWorkspaceWindow(workspaceSession.Id, themeSelection.Own, defaultShell, preferredDomain, Workspace).Show();
                }
                return Task.CompletedTask;
            });
        if (!isDiagnostic)
            yield return new("New window", "", () =>
            {
                new TerminalWindow().Show();
                return Task.CompletedTask;
            }, Category: PaletteCategory.Window, Id: "window.new");
        if (!tools.IsVisible && selectedView is { } textView)
        {
            var textScreen = displayedTab;
            var textControl = ActiveTerminal;
            var targetLabel = textScreen is Guid screenId
                ? $"{PaletteScreenLabel(screenId)} / {PalettePaneLabel(screenId, textView)}"
                : PaletteSessionLabel();
            bool TextSizeTargetIsCurrent() => !tools.IsVisible && currentTarget() && ActiveViewId == textView &&
                displayedTab == textScreen && ReferenceEquals(textControl, ActiveTerminal);
            foreach (var action in PanePalette.TextSizeActions(textControl.TerminalFontSize, targetLabel,
                bindings.TerminalTextShortcut(8), bindings.TerminalTextShortcut(9), bindings.TerminalTextShortcut(10),
                sizeAction =>
                {
                    if (TextSizeTargetIsCurrent()) ApplyTextSizeAction(sizeAction);
                    return Task.CompletedTask;
                }))
                yield return action with { TargetId = textView };
        }
        yield return new("Open log folder", "", UiFailureReporter.OpenLogFolderAsync, "failure error diagnostics",
            PaletteCategory.App, Id: "logs.open");
        foreach (var action in NoticeCommands()) yield return action;
        if (controller.Busy) yield break;
        if (selectedView is { } view && capabilities.Find(CapabilityRegistry.FontSize) is not null)
        {
            foreach (var action in PanePalette.FontSizes(size => { if (currentTarget()) SetAlcFontSize(view, size); }))
                yield return action with { TargetId = view };
        }
        if (PreviewFeatures.ExtensionsEnabled)
        {
            yield return new("Manage external extensions", "", ChooseExtensionsAsync);
            foreach (var operation in ExtensionPalette.Operations(registeredExtensions, ChooseExtensionsAsync))
                yield return operation;
        }
        var host = new HostPalette(controller);
        if (!controller.Connected)
        {
            yield return new("Reconnect", "", ReconnectAsync, "connect session host", PaletteCategory.App,
                Id: "host.reconnect");
            yield break;
        }
        var options = SessionPalette.LaunchOptions(() => OpenSettingsTargetAsync(new("sessions", "sessions.shell")),
            ChooseCliAsync, ReviewSavedToolAsync, () => OpenSettingsTargetAsync(new("sessions", "sessions.domain")));
        foreach (var action in host.LaunchOptions(options))
            yield return action;
        if (CanTakeControl)
            yield return new("Take control", "", () => CanTakeControl ? selection.RunAsync(TakeAsync) : Task.CompletedTask,
                "claim writer", PaletteCategory.Terminal, terminalLabel, Id: "terminal.take");
        if (!tools.IsVisible && terminal is { Exited: false } liveTerminal)
        {
            var target = new OverviewTarget(ActiveController.Generation, liveTerminal);
            yield return new("Preview terminal", "", () => PreviewPaletteTerminalAsync(target, currentTarget),
                "read only snapshot", PaletteCategory.Terminal, terminalLabel, Id: "terminal.preview");
        }
        var close = CloseTarget;
        if (close.Command(() => CloseCurrentAsync(close, currentTarget)) is { } command)
            yield return close.Screen is Guid closingScreen && close.Tool is null
                ? command with { Category = PaletteCategory.Screen, Target = PaletteScreenLabel(closingScreen),
                    Aliases = "close detach tab", Id = "screen.detach", TargetId = closingScreen }
                : command;
        var hostGeneration = controller.Generation;
        foreach (var action in host.Terminals(preferred, id => SelectAsync(id), NewTabAsync, () => CanLaunch, OfferedShells,
            ShellChoiceName))
            yield return action.When(() => controller.Connected && controller.Generation == hostGeneration);
        if (!tools.IsVisible && terminal is { Exited: false })
            yield return selection.End(() => !tools.IsVisible, terminalLabel,
                ActionBlocker(CapabilityRegistry.EndSession, selectedView));
    }

    private IEnumerable<WorkspaceCommand> SettingsFieldCommands()
    {
        foreach (var action in WorkspacePalette.Settings(SettingsFieldCatalog.PaletteCatalog,
            OpenSettingsTargetAsync, CanNavigateSettingsTarget))
            yield return action;
    }

    private bool CanNavigateSettingsTarget(SettingsTarget target) =>
        target.FieldId != "appearance.theme" || HasThemeCapability;
}
