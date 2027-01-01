using AL.Commands;
using AL.FailureLog;
using AL.Session.Contracts;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void ToggleOverview()
    {
        if (ToolPageHidesExplorer) return;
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
    private async Task<bool> NewTabAsync(string? shell = null) => await NewScreenAsync(shell, null) is not null;

    private async Task<SessionInfo?> NewScreenAsync(string? shell, string? folder)
    {
        if (closing || openingScreen || !AllowsAction(CapabilityRegistry.NewSession) || !controller.Connected || controller.Busy) return null;
        shell ??= defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (shell is null) return null;
        if (!ShellSelection.CanStart(shell, controller.Shells))
        {
            Notify($"{ShellName(shell)} is unavailable. Choose a default shell in Settings.", NoticeSeverity.Warning);
            return null;
        }
        openingScreen = true;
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

    private WorkspaceCloseTarget CloseTarget => new(tools.Current, displayedTab);

    private Task CloseCurrentAsync(WorkspaceCloseTarget target, Func<bool>? stillSelected = null)
    {
        if (target.Tool is { } tool)
        {
            if (tools.Current == tool) tools.Close(tool);
        }
        else if (target.Screen is Guid screen && displayedTab == screen &&
            (stillSelected is null || !tools.IsVisible && stillSelected()))
            return CloseActivePaneAsync();
        return Task.CompletedTask;
    }

    private void WorkspaceKeyDown(object? sender, KeyEventArgs e) =>
        _ = UiCommand.RunAsync(() => HandleWorkspaceKeyAsync(e), "Handle window shortcut");

    private async Task HandleWorkspaceKeyAsync(KeyEventArgs e)
    {
        // A shortcut that is being recorded takes every key, also those of the window.
        if (settingsView?.IsRecordingShortcut == true) return;
        if (AlDialogHost.For(this).IsOpen) return;
        if (HandleAssistantInput(e)) return;
        if (WorkspaceShortcuts.TypesText(e.Key, e.KeyModifiers, TypesWithAltGr)) return;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None &&
            tools.Current == "Settings" && !palette.IsVisible && !alcPanel.IsVisible &&
            settingsView?.TryClearSearch() == true)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None &&
            tools.Current == "Sessions" && !palette.IsVisible && !alcPanel.IsVisible && catalogView.TryCancelRename())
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
        if (new KeyChord(e.Key, e.KeyModifiers) == bindings[WorkspaceActionIds.Home])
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
            if (!tools.IsVisible && !search.IsVisible && inspectorDock.IsKeyboardFocusWithin &&
                e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                EscapeDock();
                return;
            }
            e.Handled = true;
            if (await TryPaneShortcut(e)) return;
        }
        var shortcut = overlay ?? shortcuts.Workspace(e.Key, e.KeyModifiers, bindings);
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
            case WorkspaceKeyAction.HideInspector: EscapeDock(); break;
            case WorkspaceKeyAction.HideOverview: ToggleOverview(); break;
            case WorkspaceKeyAction.ReturnToTerminal: tools.Leave(); break;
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
            palette.Open(ShowingFiles ? CommandsForFiles().Concat(Commands()) : Commands());
        }
    }

    private bool CommandsAvailable => !closing && !AlDialogHost.For(this).IsOpen;

    private string? LaunchBlocker => !controller.Connected ? "Connect to the session host first."
        : openingScreen || controller.Busy ? "Wait for the current host operation to finish."
        : controller.Shells.Count == 0 ? "No shell is available on this host."
        : !AllowsAction(CapabilityRegistry.NewSession) ? "A new terminal cannot be started now."
        : null;

    internal bool CanLaunch => LaunchBlocker is null;

    private bool CanCreateWorkspace => !closing && !openingWorkspace && AllowsAction(CapabilityRegistry.NewSession);

    private Task ExecuteShellAsync(ShellAction action)
    {
        if (!CommandsAvailable) return Task.CompletedTask;
        switch (action)
        {
            case ShellAction.NewScreen when LaunchBlocker is { } reason: Notify(reason, NoticeSeverity.Warning); break;
            case ShellAction.NewScreen: return NewTabAsync();
            case ShellAction.NewSession when CanCreateWorkspace: return NewSessionAsync();
            case ShellAction.NewSession: Notify("A new session cannot be created now. Try again.", NoticeSeverity.Warning); break;
            case ShellAction.Overview: ToggleOverview(); break;
            case ShellAction.FullScreen: ToggleFullScreen(); break;
            case ShellAction.Settings: return OpenSettingsAsync();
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

    // Every command is listed. One that cannot run says why.
    private IEnumerable<WorkspaceCommand> AvailableCommands()
    {
        yield return new("Ask AL", "", OpenAssistantAsync, "memory activity timeline right dock AI", PaletteCategory.Window,
            Id: WorkspaceActionIds.AskAssistant);
        yield return new("Open Ask AL in right dock", "", OpenAssistantDockAsync, "memory panel AI",
            PaletteCategory.Window, Id: "assistant.dock");
        yield return new("AL Assistant settings…", "", ConfigureAssistantAsync,
            "memory models account projects privacy", PaletteCategory.Window, Id: "assistant.settings");
        yield return new("STT settings…", "", () => ShowAssistantSettingsAsync(voiceFirst: true),
            "speech microphone device CUDA GPU CPU benchmark", PaletteCategory.Window, Id: "voice.settings");
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var selectedView = ActiveViewId;
        var currentTarget = CapturePaletteTarget(selectedView);
        var selection = new SelectionPalette(selectedView, currentTarget, RunWorkspaceActionAsync);
        var sessionLabel = PaletteSessionLabel();
        var terminal = ActiveController.Current;
        var running = terminal is { Exited: false };
        var terminalLabel = terminal is null ? "" : $"{ShellName(terminal.Shell)} · PID {terminal.ProcessId}";
        var screen = displayedTab;
        var layout = ActiveLayout;
        var state = new CommandAvailability(screen is not null && layout is not null, tools.IsVisible,
            !controller.Connected, controller.Busy);
        var screenId = screen ?? Guid.Empty;
        var paneId = layout?.ActivePaneId ?? Guid.Empty;
        var screenLabel = screen is Guid shown ? PaletteScreenLabel(shown) : "";
        var paneLabel = screen is Guid paneScreen && layout is not null
            ? $"{screenLabel} / {PalettePaneLabel(paneScreen, layout.ActivePaneId)}" : "";
        // What is shown when the palette opens is what a command acts on.
        bool SameScreen() => !tools.IsVisible && ActiveLayout == layout && currentTarget();
        var idle = running ? null : CommandAvailability.NoTerminal;

        foreach (var navigationCommand in PaletteNavigationCommands(state)) yield return navigationCommand;
        foreach (var connection in ConnectionCommands(state)) yield return connection;
        foreach (var action in TerminalTextCommands()) yield return action;
        foreach (var action in ProductivityActions()) yield return action;
        yield return NextWaitingAgentCommand();
        yield return ShellBinding.Bind(ShellAction.NewScreen, ExecuteShellAsync,
            preferred is null ? "" : ShellChoiceName(preferred)) with
        {
            Target = sessionLabel, TargetId = Workspace.Id,
            UnavailableReason = LaunchBlocker is { } blocker ? state.Host ?? blocker : null
        };
        foreach (var action in SessionPalette.Catalog(OpenSessionCatalogAsync, RenameSessionAsync))
            yield return action.Id == "session.rename" ? action with { Target = sessionLabel } : action;
        // A session that a window shows has its own entry, "Go to session".
        var shownSessions = OpenSessionWindows().Where(window => window.tabs.Views.Count > 0)
            .Select(window => window.Workspace.Id).ToHashSet();
        foreach (var action in SessionPalette.Saved(
            SavedSessionNames.Current.Where(session => !shownSessions.Contains(session.Id)), OpenFromHomeAsync))
            yield return action;
        foreach (var action in WorkspacePalette.TabVisibility(sessionTabs.IsVisible,
            visible => sessionTabs.IsVisible = visible))
            yield return action;
        foreach (var action in selection.Screen(screenId, paneId, RenameNodeAsync, RecoverScreenCommand,
            RecoverScreenAsync, screenLabel, paneLabel))
            yield return action.Blocked(state.HasTerminal ? null : CommandAvailability.NoTerminal)
                .Blocked(action.Id == "screen.recover" && state.HasTerminal && !CanRecoverScreen(screenId)
                    ? state.Terminal ?? "No ended terminal to start" : null);
        yield return new WorkspaceCommand("Close screen", "", () => CloseScreenAsync(screenId),
            "close tab detach", PaletteCategory.Screen, screenLabel, state.Screen, "screen.close", screenId)
            .When(SameScreen);
        yield return new WorkspaceCommand("Move to background", "", () => MoveToBackgroundAsync(screenId, paneId),
            "detach keep running close pane", PaletteCategory.Pane, paneLabel, state.Screen ?? idle ?? state.Host,
            "pane.background", paneId).When(SameScreen);
        yield return new WorkspaceCommand("Reopen closed screen", "", ReopenClosedScreenAsync,
            "undo close tab restore", PaletteCategory.Screen, UnavailableReason: ReopenBlocker, Id: "screen.reopen");
        yield return ShellBinding.Bind(ShellAction.NewSession, ExecuteShellAsync)
            .Blocked(CanCreateWorkspace ? null : state.Host ?? "A new terminal cannot be started now.");
        var contributedTarget = CaptureCommandTarget(selectedView);
        foreach (var action in Contributed.Palette(selectedView,
            () => CommandsAvailable ? CommandBlocker(contributedTarget) : ContributedCommands.Unavailable,
            ShowCommandResult))
            yield return WithSignInState(action);
        yield return new(AccountMenu.AddLabel, "", AddAgentAccountAsync, "new agent login",
            PaletteCategory.Session, Id: "agents.add");
        yield return new(AccountMenu.ManageLabel, "", () => OpenSettingsTargetAsync(new SettingsTarget("agents")),
            "agent sign in", PaletteCategory.App, Id: "agents.manage");
        foreach (var action in ScreenCommands())
        {
            var screenAction = action.Category == PaletteCategory.App
                ? action with { Category = PaletteCategory.Screen, Target = screenLabel }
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
        yield return ShellBinding.Bind(ShellAction.Settings, ExecuteShellAsync);
        foreach (var action in SettingsFieldCommands()) yield return action;
        foreach (var projectCommand in ProjectCommands()) yield return projectCommand;
        foreach (var action in WorkspacePalette.Resources(
            () => OpenWorkspaceToolAsync("Resources"), OpenBudgetsAsync))
            yield return action;
        yield return ShellBinding.Bind(ShellAction.Inspector, ExecuteShellAsync)
            .Blocked(tools.IsVisible ? CommandAvailability.ReturnToTerminal : null);
        foreach (var action in DockCommands()) yield return action;
        var visiblePanes = VisiblePaneTree;
        foreach (var action in PanePalette.Navigation(paneId, layout, visiblePanes,
            destination => FocusVisiblePaneAsync(visiblePanes, destination),
            direction => layout is null ? Task.CompletedTask : ResizePaneAsync(layout, paneId, direction),
            () => layout is null ? Task.CompletedTask : TogglePaneZoomAsync(layout, paneId),
            () => layout is null ? Task.CompletedTask : EqualizePaneSplitsAsync(layout, paneId)))
            yield return (action with { Target = paneLabel }).Blocked(state.Screen).When(SameScreen);
        var handle = ActivePaneHandle();
        foreach (var action in PanePalette.Layout(layout?.Panes.Count ?? 0,
            handle is { MovesToScreens: true } ? OtherScreens(paneId) : [],
            handle?.Controller.Current is { Exited: false },
            axis => SplitWorkspaceAsync(axis),
            destination => handle is null ? Task.CompletedTask : handle.MoveAsync(destination),
            () => SwapWithNext(paneId)))
            yield return (action with { TargetId = paneId, Target = paneLabel }).Blocked(state.Screen).When(SameScreen);
        yield return new(CommandsPanel.ConsoleName, "", () => { OpenAlc(); return Task.CompletedTask; },
            Aliases: "commands", Id: WorkspaceActionIds.CommandConsole);
        var shortcutsTarget = SettingsFieldCatalog.Catalog.Single(entry => entry.Target.FieldId == "keyboard.shortcuts").Target;
        yield return new("Change keyboard shortcuts…", "", () => OpenSettingsTargetAsync(shortcutsTarget),
            Aliases: "configure commands palette key bindings");
        foreach (var action in WorkspacePalette.Recovery(SaveMainLayoutAsync, OpenSessionRecoveryAsync, EditRecoverySettingsAsync))
            yield return action.Id == "layout.save"
                ? action.Blocked(state.HasTerminal ? null : CommandAvailability.NoTerminal) : action;
        var keepBlocked = state.Terminal ?? (ActiveController.Frame is not { } frame ? CommandAvailability.NoTerminal
            : ActiveController.ActiveWriter is null ? CommandAvailability.ReadOnly
            : frame.Alternate ? "The program uses the full screen" : null);
        foreach (var action in WorkspacePalette.Archives(() => selection.RunAsync(ArchiveTerminalAsync), keepBlocked,
            ViewArchiveAsync, DeleteArchiveAsync))
            yield return action;
        yield return new("Restore a layout…", "", OpenSessionLayoutsAsync, "open saved workspace layout resume",
            PaletteCategory.Session, Id: "layout.restore");
        var paneSession = controller.Current is { Exited: false } current ? current.Id : (Guid?)null;
        yield return new("Open this terminal in a pane window", "", () =>
        {
            if (currentTarget() && controller.Current is { Exited: false } alive && alive.Id == paneSession)
            {
                if (WorkspaceWindowLimit.Refusal(Workspace) is { } refusal) Notify(refusal, NoticeSeverity.Warning);
                else new PaneWorkspaceWindow(alive.Id, themeSelection.Own, defaultShell, preferredDomain, Workspace).Show();
            }
            return Task.CompletedTask;
        }, "open pane workspace", PaletteCategory.Window,
            UnavailableReason: paneSession is null ? CommandAvailability.NoTerminal : null, Id: "window.pane");
        yield return new("New window", "", () =>
        {
            new TerminalWindow().Show();
            return Task.CompletedTask;
        }, Category: PaletteCategory.Window, Id: "window.new");
        var textControl = ActiveTerminal;
        var textBlocked = tools.IsVisible ? CommandAvailability.ReturnToTerminal
            : selectedView is null ? CommandAvailability.NoTerminal : null;
        var textLabel = screen is Guid textScreen && selectedView is { } labelled
            ? $"{screenLabel} / {PalettePaneLabel(textScreen, labelled)}" : sessionLabel;
        bool TextSizeTargetIsCurrent() => !tools.IsVisible && currentTarget() && ActiveViewId == selectedView &&
            displayedTab == screen && ReferenceEquals(textControl, ActiveTerminal);
        foreach (var action in PanePalette.TextSizeActions(textControl.TerminalFontSize, textLabel,
            sizeAction =>
            {
                if (TextSizeTargetIsCurrent()) ApplyTextSizeAction(sizeAction);
                return Task.CompletedTask;
            }))
            yield return (action with { TargetId = selectedView }).Blocked(textBlocked);
        yield return new("Open log folder", "", UiFailureReporter.OpenLogFolderAsync, "logs failure error diagnostics",
            PaletteCategory.App, Id: "logs.open");
        foreach (var action in NoticeCommands()) yield return action;
        if (capabilities.Find(CapabilityRegistry.FontSize) is not null)
        {
            foreach (var action in PanePalette.FontSizes(size =>
                { if (selectedView is { } sized && currentTarget()) SetAlcFontSize(sized, size); }))
                yield return (action with { TargetId = selectedView })
                    .Blocked(textBlocked ?? (controller.Busy ? CommandAvailability.Busy : null));
        }
        if (PreviewFeatures.ExtensionsEnabled)
        {
            yield return new("Manage external extensions", "", ChooseExtensionsAsync);
            foreach (var operation in ExtensionPalette.Operations(registeredExtensions, ChooseExtensionsAsync))
                yield return operation;
        }
        var host = new HostPalette(controller);
        yield return new("Reconnect to the session host", "", ReconnectAsync, "connect reconnect", PaletteCategory.App,
            Id: "host.reconnect",
            UnavailableReason: controller.Connected ? "Already connected to the session host" : null);
        yield return new("End all terminals in background…", "", EndBackgroundTerminalsAsync, "kill stop background",
            PaletteCategory.Terminal, Id: "background.end",
            UnavailableReason: state.Host ??
                (TerminalsInBackground() == 0 ? "No terminals are in background." : null));
        var options = SessionPalette.LaunchOptions(() => OpenSettingsTargetAsync(new("sessions", "sessions.shell")),
            ChooseCliAsync, ReviewSavedToolAsync, () => OpenSettingsTargetAsync(new("sessions", "sessions.domain")));
        foreach (var action in host.LaunchOptions(options))
            yield return action.Blocked(state.Host);
        yield return new("Take control", "", () => CanTakeControl ? selection.RunAsync(TakeAsync) : Task.CompletedTask,
            "claim write writer", PaletteCategory.Terminal, terminalLabel,
            CanTakeControl ? null : state.Terminal ?? idle ?? "This window already has control", "terminal.take");
        var preview = terminal is { Exited: false } live ? new OverviewTarget(ActiveController.Generation, live) : null;
        yield return new("Preview terminal", "",
            () => preview is null ? Task.CompletedTask : PreviewPaletteTerminalAsync(preview, currentTarget),
            "read only snapshot", PaletteCategory.Terminal, terminalLabel, state.Screen ?? idle, "terminal.preview");
        var close = CloseTarget;
        var closeCommand = close.Command(() => CloseCurrentAsync(close, currentTarget),
            bindings.Text(WorkspaceActionIds.PaneClose));
        if (closeCommand is not null)
            yield return close.Screen is Guid closingScreen && close.Tool is null
                ? closeCommand with { TargetId = closingScreen, Target = paneLabel.Length > 0 ? paneLabel : screenLabel }
                : closeCommand;
        if (closeCommand is not { Id: WorkspaceActionIds.PaneClose })
            yield return new("Close pane", "", () => Task.CompletedTask, "detach panel", PaletteCategory.Pane,
                UnavailableReason: state.Screen ?? CommandAvailability.NoTerminal, Id: WorkspaceActionIds.PaneClose);
        var hostGeneration = controller.Generation;
        foreach (var action in host.Terminals(preferred, id => SelectAsync(id), NewTabAsync, () => CanLaunch, OfferedShells,
            ShellChoiceName))
            yield return action.Blocked(state.Host)
                .When(() => controller.Connected && controller.Generation == hostGeneration);
        yield return selection.End(() => !tools.IsVisible, terminalLabel,
            state.Terminal ?? idle ?? ActionBlocker(CapabilityRegistry.EndSession, selectedView));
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
