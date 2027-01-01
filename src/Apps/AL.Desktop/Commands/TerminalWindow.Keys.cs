using Avalonia.Input;

namespace AL.Desktop;

// Which surface gets a key, and what the window does with the ones that are its own.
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
            case WorkspaceKeyAction.Command: await RunCommandAsync(shortcut.Command!); break;
            case WorkspaceKeyAction.ToggleCommands:
                if (alcPanel.IsVisible) alcPanel.Dismiss();
                else OpenAlc();
                break;
            case WorkspaceKeyAction.TogglePalette: TogglePalette(); break;
            case WorkspaceKeyAction.HideInspector: EscapeDock(); break;
            case WorkspaceKeyAction.HideOverview: ToggleOverview(); break;
            case WorkspaceKeyAction.ReturnToTerminal: tools.Leave(); break;
            case WorkspaceKeyAction.CloseCurrent: await RunCommandAsync(close.CommandId); break;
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
}
