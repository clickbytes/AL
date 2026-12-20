using Avalonia.Input;

namespace AL.Desktop;

internal enum WorkspaceKeyAction
{
    PassThrough, Consume, DismissSearch, OpenSearch, ToggleCommands, CommandsInput,
    TogglePalette, PaletteInput, Shell, HideInspector, HideOverview, ReturnToTerminal,
    CloseCurrent, Next, Previous
}

// A handler that receives delegated input decides whether to mark it handled.
// The remaining actions are owned by the workspace, including a blocked search shortcut.
internal readonly record struct WorkspaceShortcut(WorkspaceKeyAction Action, ShellAction Shell = default)
{
    internal bool Handled => Action is not (WorkspaceKeyAction.PassThrough or
        WorkspaceKeyAction.CommandsInput or WorkspaceKeyAction.PaletteInput);
}

internal readonly record struct WorkspaceShortcuts(
    bool SearchVisible, bool CommandsVisible, bool PaletteVisible, bool ToolVisible,
    bool NarrowInspector, bool NarrowOverview, bool CanClose)
{
    private const KeyModifiers Chord = KeyModifiers.Control | KeyModifiers.Shift;

    internal static bool TryPaneAction(ShortcutSelection bindings, Key key, KeyModifiers modifiers, out int index)
    {
        index = -1;
        if (modifiers != Chord) return false;
        var keys = bindings.Keys;
        for (var candidate = 2; candidate < keys.Length; candidate++)
        {
            if (candidate is >= 8 and <= 10 || keys[candidate] != key) continue;
            index = candidate;
            return true;
        }
        return false;
    }

    // Overlay handlers always precede pane navigation and the fixed shell bindings.
    internal WorkspaceShortcut? Overlay(Key key, KeyModifiers modifiers, bool commandsShortcut, bool paletteShortcut)
    {
        if (key == Key.F && modifiers == Chord)
        {
            if (SearchVisible) return new(WorkspaceKeyAction.DismissSearch);
            return new(ToolVisible || CommandsVisible || PaletteVisible
                ? WorkspaceKeyAction.Consume : WorkspaceKeyAction.OpenSearch);
        }
        if (SearchVisible && key == Key.Escape) return new(WorkspaceKeyAction.DismissSearch);
        if (commandsShortcut) return new(WorkspaceKeyAction.ToggleCommands);
        if (CommandsVisible) return new(WorkspaceKeyAction.CommandsInput);
        if (paletteShortcut) return new(WorkspaceKeyAction.TogglePalette);
        if (PaletteVisible) return new(WorkspaceKeyAction.PaletteInput);
        return null;
    }

    internal WorkspaceShortcut Workspace(Key key, KeyModifiers modifiers)
    {
        if (ShellBinding.Resolve(key, modifiers) is { } binding)
            return new(WorkspaceKeyAction.Shell, binding.Action);
        return (key, modifiers) switch
        {
            (Key.Escape, KeyModifiers.None) when ToolVisible => new(WorkspaceKeyAction.ReturnToTerminal),
            (Key.Escape, KeyModifiers.None) when NarrowInspector => new(WorkspaceKeyAction.HideInspector),
            (Key.Escape, KeyModifiers.None) when NarrowOverview => new(WorkspaceKeyAction.HideOverview),
            (Key.W, Chord) when CanClose => new(WorkspaceKeyAction.CloseCurrent),
            (Key.Tab, KeyModifiers.Control) => new(WorkspaceKeyAction.Next),
            (Key.Tab, Chord) => new(WorkspaceKeyAction.Previous),
            _ => new(WorkspaceKeyAction.PassThrough)
        };
    }
}
