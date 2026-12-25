namespace AL.Desktop;

/// <summary>What the preferences say about the keyboard, mouse and cursor of a terminal.</summary>
internal sealed record TerminalInputOptions(ShortcutSelection Shortcuts, bool CtrlWheelZoom, bool CopyOnSelect,
    bool RightClickPaste, CursorPreference Cursor)
{
    internal static TerminalInputOptions From(ShortcutSelection shortcuts, DesktopPreferences preferences) =>
        new(shortcuts, preferences.CtrlWheelZoom, preferences.CopyOnSelect, preferences.RightClickPaste,
            new(preferences.CursorShape, preferences.CursorBlink, preferences.ReducedEffects == true));
}
