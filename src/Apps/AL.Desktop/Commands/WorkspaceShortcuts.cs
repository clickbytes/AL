using System.Diagnostics.CodeAnalysis;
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

    /// <summary>A shortcut of the active pane or of the screens. The shell, the overlays and the view take the rest.</summary>
    internal static bool TryPaneAction(ShortcutSelection bindings, Key key, KeyModifiers modifiers,
        Func<Key, bool> typesWithAltGr, [NotNullWhen(true)] out ShortcutAction? action)
    {
        action = null;
        if (bindings.Match(key, modifiers) is not { } found || ShellBinding.Handles(found.Id) ||
            found.Id is WorkspaceActionIds.CommandConsole or WorkspaceActionIds.CommandPalette or
                WorkspaceActionIds.PaneClose or WorkspaceActionIds.TextSize) return false;
        // AltGr is Control+Alt: a layout that types a character with this digit keeps it.
        if (modifiers == (KeyModifiers.Control | KeyModifiers.Alt) && key is >= Key.D0 and <= Key.D9 &&
            typesWithAltGr(key)) return false;
        action = found;
        return true;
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

    internal WorkspaceShortcut Workspace(Key key, KeyModifiers modifiers, ShortcutSelection bindings)
    {
        if (ShellBinding.Resolve(bindings, key, modifiers) is { } action)
            return new(WorkspaceKeyAction.Shell, action);
        if (CanClose && bindings.Matches(WorkspaceActionIds.PaneClose, key, modifiers))
            return new(WorkspaceKeyAction.CloseCurrent);
        return (key, modifiers) switch
        {
            (Key.Escape, KeyModifiers.None) when ToolVisible => new(WorkspaceKeyAction.ReturnToTerminal),
            (Key.Escape, KeyModifiers.None) when NarrowInspector => new(WorkspaceKeyAction.HideInspector),
            (Key.Escape, KeyModifiers.None) when NarrowOverview => new(WorkspaceKeyAction.HideOverview),
            (Key.Tab, KeyModifiers.Control) => new(WorkspaceKeyAction.Next),
            (Key.Tab, Chord) => new(WorkspaceKeyAction.Previous),
            _ => new(WorkspaceKeyAction.PassThrough)
        };
    }
}
