namespace AL.Desktop;

/// <summary>What the preferences say about the keyboard and mouse of a terminal.</summary>
internal sealed record TerminalInputOptions(ShortcutSelection Shortcuts, bool CtrlWheelZoom, bool CopyOnSelect,
    bool RightClickPaste)
{
    internal static TerminalInputOptions From(ShortcutSelection shortcuts, DesktopPreferences preferences) =>
        new(shortcuts, preferences.CtrlWheelZoom, preferences.CopyOnSelect, preferences.RightClickPaste);
}
