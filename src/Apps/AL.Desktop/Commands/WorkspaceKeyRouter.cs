using Avalonia.Input;

namespace AL.Desktop;

internal sealed record ShortcutTargets(
    Func<bool> Recording,
    Func<KeyEventArgs, bool> AssistantInput,
    Func<string?, bool> DismissPageInput,
    Action ToggleHome,
    Func<bool> CancelDrag,
    Func<WorkspaceCloseTarget> CloseTarget,
    Action EscapeDock,
    Action ToggleExplorer,
    Action OpenConsole,
    Func<int, Task> Cycle,
    Func<IEnumerable<WorkspaceCommand>> PaletteCommands);

// Overlay keys precede terminal shortcuts. Unmatched chords still reach the terminal.
internal sealed class WorkspaceKeyRouter(
    ShortcutBindings bindings,
    PaneShortcuts panes,
    WorkspaceToolHost tools,
    SidePanels sides,
    TerminalSearchPanel search,
    CommandsPanel alcPanel,
    CommandPalette palette,
    IDialogs dialogs,
    ICommandRunner commands,
    ShortcutTargets targets)
{
    internal async Task HandleAsync(KeyEventArgs e)
    {
        // A shortcut that is being recorded takes every key, also those of the window.
        if (targets.Recording()) return;
        if (dialogs.IsOpen) return;
        if (targets.AssistantInput(e)) return;
        if (WorkspaceShortcuts.TypesText(e.Key, e.KeyModifiers, bindings.TypesWithAltGr)) return;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None &&
            !palette.IsVisible && !alcPanel.IsVisible && targets.DismissPageInput(tools.Current))
        {
            e.Handled = true;
            return;
        }
        if (new KeyChord(e.Key, e.KeyModifiers) == bindings.Selection[WorkspaceActionIds.Home])
        {
            e.Handled = true;
            targets.ToggleHome();
            return;
        }
        if (e.Key == Key.Escape && targets.CancelDrag())
        {
            e.Handled = true;
            return;
        }
        var close = targets.CloseTarget();
        var shortcuts = new WorkspaceShortcuts(search.IsVisible, alcPanel.IsVisible, palette.IsVisible,
            tools.IsVisible, sides.Narrow && sides.Dock.IsVisible, sides.Narrow && sides.Explorer.IsVisible, close.Available);
        var overlay = shortcuts.Overlay(e.Key, e.KeyModifiers, bindings.IsAlcShortcut(e), bindings.IsPaletteShortcut(e));
        if (overlay is null)
        {
            if (!tools.IsVisible && !search.IsVisible && sides.Dock.IsKeyboardFocusWithin &&
                e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                targets.EscapeDock();
                return;
            }
            e.Handled = true;
            if (await panes.TryAsync(e)) return;
        }
        var shortcut = overlay ?? shortcuts.Workspace(e.Key, e.KeyModifiers, bindings.Selection);
        if (shortcut.Action == WorkspaceKeyAction.CommandsInput) { await alcPanel.HandleAsync(e); return; }
        if (shortcut.Action == WorkspaceKeyAction.PaletteInput) { await palette.HandleAsync(e); return; }

        e.Handled = shortcut.Handled;
        switch (shortcut.Action)
        {
            case WorkspaceKeyAction.DismissSearch: search.Dismiss(); break;
            case WorkspaceKeyAction.Command: await commands.RunAsync(shortcut.Command!); break;
            case WorkspaceKeyAction.ToggleCommands:
                if (alcPanel.IsVisible) alcPanel.Dismiss();
                else targets.OpenConsole();
                break;
            case WorkspaceKeyAction.TogglePalette: TogglePalette(); break;
            case WorkspaceKeyAction.HideInspector: targets.EscapeDock(); break;
            case WorkspaceKeyAction.HideOverview: targets.ToggleExplorer(); break;
            case WorkspaceKeyAction.ReturnToTerminal: tools.Leave(); break;
            case WorkspaceKeyAction.CloseCurrent: await commands.RunAsync(close.CommandId); break;
            case WorkspaceKeyAction.Next: await targets.Cycle(1); break;
            case WorkspaceKeyAction.Previous: await targets.Cycle(-1); break;
        }
    }

    internal void TogglePalette()
    {
        if (palette.IsVisible) palette.Dismiss();
        else
        {
            search.Dismiss(false);
            if (alcPanel.IsVisible) alcPanel.Dismiss();
            palette.Open(targets.PaletteCommands());
        }
    }
}
