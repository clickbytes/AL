using System.Diagnostics.CodeAnalysis;
using Avalonia.Input;

namespace AL.Desktop;

internal enum WorkspaceKeyAction
{
    PassThrough, Consume, DismissSearch, Command, ToggleCommands, CommandsInput,
    TogglePalette, PaletteInput, HideInspector, HideOverview, ReturnToTerminal,
    CloseCurrent, Next, Previous
}

// A handler that receives delegated input decides whether to mark it handled.
// The remaining actions are owned by the workspace, including a blocked search shortcut.
/// <param name="Command">The ID of the command that the key runs.</param>
internal readonly record struct WorkspaceShortcut(WorkspaceKeyAction Action, string? Command = null)
{
    internal bool Handled => Action is not (WorkspaceKeyAction.PassThrough or
        WorkspaceKeyAction.CommandsInput or WorkspaceKeyAction.PaletteInput);
}

internal readonly record struct WorkspaceShortcuts(
    bool SearchVisible, bool CommandsVisible, bool PaletteVisible, bool ToolVisible,
    bool NarrowInspector, bool NarrowOverview, bool CanClose)
{
    private const KeyModifiers Chord = KeyModifiers.Control | KeyModifiers.Shift;

    // These also work from a tool page. The other shortcuts of the catalog belong to the panes and the screens.
    private static readonly string[] fromEveryPage =
    [
        WorkspaceActionIds.NewScreen, WorkspaceActionIds.NewSession, WorkspaceActionIds.Explorer,
        WorkspaceActionIds.Details, WorkspaceActionIds.FullScreen, WorkspaceActionIds.Settings
    ];

    /// <summary>The command of a shortcut that works from every page, or null for another key.</summary>
    internal static string? FromEveryPage(ShortcutSelection bindings, Key key, KeyModifiers modifiers) =>
        bindings.Match(key, modifiers) is { } pressed && fromEveryPage.Contains(pressed.Id) ? pressed.Id : null;

    /// <summary>
    /// AltGr is Control+Alt: a chord that types a character on the layout belongs to the program, whatever it is
    /// bound to. Every window asks this before it matches any shortcut.
    /// </summary>
    /// <param name="typesWithAltGr">Whether AltGr with the key types, and whether with Shift too.</param>
    internal static bool TypesText(Key key, KeyModifiers modifiers, Func<Key, bool, bool> typesWithAltGr)
    {
        const KeyModifiers altGr = KeyModifiers.Control | KeyModifiers.Alt;
        return (modifiers & altGr) == altGr && typesWithAltGr(key, modifiers.HasFlag(KeyModifiers.Shift));
    }

    /// <summary>A shortcut of the active pane or of the screens. The shell, the overlays and the view take the rest.</summary>
    internal static bool TryPaneAction(ShortcutSelection bindings, Key key, KeyModifiers modifiers,
        [NotNullWhen(true)] out ShortcutAction? action)
    {
        action = null;
        if (bindings.Match(key, modifiers) is not { } found || fromEveryPage.Contains(found.Id) ||
            found.Id is WorkspaceActionIds.CommandConsole or WorkspaceActionIds.CommandPalette or
                WorkspaceActionIds.PaneClose or WorkspaceActionIds.TextSize) return false;
        action = found;
        return true;
    }

    // Overlay handlers always precede pane navigation and the fixed shell bindings.
    internal WorkspaceShortcut? Overlay(Key key, KeyModifiers modifiers, bool commandsShortcut, bool paletteShortcut)
    {
        if (key == Key.F && modifiers == Chord)
        {
            if (SearchVisible) return new(WorkspaceKeyAction.DismissSearch);
            return ToolVisible || CommandsVisible || PaletteVisible ? new(WorkspaceKeyAction.Consume)
                : new(WorkspaceKeyAction.Command, WorkspaceActionIds.Find);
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
        if (FromEveryPage(bindings, key, modifiers) is { } command)
            return new(WorkspaceKeyAction.Command, command);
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
