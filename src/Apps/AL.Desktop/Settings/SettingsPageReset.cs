namespace AL.Desktop;

/// <summary>What "Reset this page" returns to the defaults on each page, and how the confirmation names it.</summary>
/// <param name="List">The settings in the words of the page.</param>
/// <param name="Patch">The one save that returns them.</param>
internal sealed record SettingsPageReset(string Page, string List, Func<DesktopPreferences, DesktopPreferences> Patch)
{
    /// <summary>The window's own theme goes with it.</summary>
    internal bool ResetsTheme { get; init; }

    /// <summary>The startup choice is not part of the preferences file and is saved beside it.</summary>
    internal bool ResetsStartup { get; init; }

    internal string Title => $"Reset {Page}?";
    internal string Message => $"These settings return to their defaults: {List}.";

    internal static SettingsPageReset? For(string pageId) => pageId switch
    {
        "appearance" => new("Appearance", "theme, interface font, terminal font, terminal text size, shadows and fades",
            p => p with
            {
                Theme = DesktopPreferences.Default.Theme, UiFamily = null, TerminalFamily = null,
                TerminalFontSize = null, ReducedEffects = null
            }) { ResetsTheme = true },
        "terminal" => new("Terminal",
            "footer readings, small graphs, resource readings in the pane header, copy on select, right-click paste, " +
            "taskbar flash, cursor shape, blinking cursor, bell, lines above the screen",
            p => p with
            {
                HiddenFooter = DesktopPreferences.Default.HiddenFooter, ShowResourceGraphs = false,
                ResourceHeader = DesktopPreferences.Default.ResourceHeader, FlashOnAgentAttention = null,
                CopyOnSelect = false, RightClickPaste = false, CursorShape = CursorShape.Bar, CursorBlink = false,
                Bell = BellAction.MarkTheTab, ScrollbackLines = null
            }),
        "sessions" => new("Sessions & startup",
            "what AL does when it starts, default shell, shell startup files, terminal limits, limit group",
            p => p with
            {
                Shell = null, LoadShellProfile = true, Domain = null,
                DefaultLimits = DesktopPreferences.Default.DefaultLimits
            }) { ResetsStartup = true },
        "keyboard" => new("Keyboard", "keyboard shortcuts, Ctrl+wheel zoom",
            p => p with { Shortcuts = null, CtrlWheelZoom = true }),
        "features" => new("Features", "Ask AL, STT and all other optional tools (on)",
            p => p with { Features = DesktopPreferences.Default.Features }),
        _ => null
    };
}
