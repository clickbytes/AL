using Avalonia.Input;

namespace AL.Desktop;

/// <param name="Place">Where the keys work, as the list of Settings says it.</param>
/// <param name="Id">The ID of the palette command that the shortcut runs.</param>
internal sealed record ShortcutAction(string Id, string? Variant, string Title, string Place, KeyChord? Default,
    bool Editable = true)
{
    internal string Key => Variant is null ? Id : $"{Id}:{Variant}";
    internal bool IsAvailable(DesktopFeatures features) => CommandFeatures.IsEnabled(Id, features, Variant);
}

/// <summary>Every shortcut of the app. The only source of the default chords.</summary>
internal static class ShortcutCatalog
{
    private const KeyModifiers Ctrl = KeyModifiers.Control;
    private const KeyModifiers Shift = KeyModifiers.Shift;
    private const KeyModifiers Alt = KeyModifiers.Alt;
    private const KeyModifiers CtrlShift = Ctrl | Shift;
    private const KeyModifiers AltShift = Alt | Shift;

    internal static IReadOnlyList<ShortcutAction> Actions { get; } = Array.AsReadOnly(Build().ToArray());

    internal static int IndexOf(string key)
    {
        for (var index = 0; index < Actions.Count; index++)
            if (Actions[index].Key == key) return index;
        return -1;
    }

    internal static ShortcutAction? Find(string id, string? variant) =>
        Actions.FirstOrDefault(action => action.Id == id && action.Variant == variant);

    private static IEnumerable<ShortcutAction> Build()
    {
        yield return new(WorkspaceActionIds.CommandConsole, null, CommandsPanel.ConsoleName, "Anywhere", new(Key.Space, CtrlShift));
        yield return new(WorkspaceActionIds.CommandPalette, null, "Command palette", "Anywhere", new(Key.P, CtrlShift));
        yield return new(WorkspaceActionIds.Settings, null, "Settings", "Anywhere", new(Key.OemComma, Ctrl));
        yield return new(WorkspaceActionIds.AgentHistory, null, "Agent history", "Anywhere", new(Key.Y, CtrlShift));
        yield return new(WorkspaceActionIds.Files, null, "Open Files", "Anywhere", new(Key.M, CtrlShift));
        yield return new(WorkspaceActionIds.AgentNextWaiting, null, "Go to the next waiting agent", "Anywhere", new(Key.A, CtrlShift));
        yield return new(WorkspaceActionIds.NewScreen, null, "New screen", "Anywhere", new(Key.T, CtrlShift));
        for (var number = 1; number <= 9; number++)
            yield return new(WorkspaceActionIds.ScreenSelect, $"{number}", $"Screen {number}", "Anywhere",
                new(Key.D0 + number, Ctrl | Alt));
        yield return new(WorkspaceActionIds.Explorer, null, "Explorer", "Anywhere", new(Key.O, CtrlShift));
        yield return new(WorkspaceActionIds.Details, null, "Details", "Anywhere", new(Key.I, CtrlShift));
        yield return new(WorkspaceActionIds.FocusDock, null, "Focus right dock", "Main window", new(Key.D, CtrlShift));
        yield return new(WorkspaceActionIds.AskAssistant, null, "Ask AL", "Main window", new(Key.R, Ctrl | KeyModifiers.Meta));
        if (VoiceProcess.Installed)
            yield return new(WorkspaceActionIds.SpeechToText, null, "Start STT", "Main window", new(Key.R, CtrlShift));
        yield return new(WorkspaceActionIds.FullScreen, null, "Full screen", "Anywhere", new(Key.F11));
        yield return new(WorkspaceActionIds.NewSession, null, "New session", "Anywhere", new(Key.N, CtrlShift));
        yield return new(WorkspaceActionIds.PaneSplitRight, null, "Split right", "Active pane", new(Key.OemPlus, AltShift));
        yield return new(WorkspaceActionIds.PaneSplitDown, null, "Split down", "Active pane", new(Key.OemMinus, AltShift));
        yield return new(WorkspaceActionIds.PaneClose, null, "Close pane", "Active pane", new(Key.W, CtrlShift));
        foreach (var (variant, key) in new[] { ("left", Key.Left), ("right", Key.Right), ("up", Key.Up), ("down", Key.Down) })
        {
            yield return new(WorkspaceActionIds.PaneFocus, variant, $"Focus pane {variant}", "Active pane", new(key, Alt));
            yield return new(WorkspaceActionIds.PaneResize, variant, $"Resize pane {variant}", "Active pane", new(key, AltShift));
        }
        yield return new(WorkspaceActionIds.PaneCycle, "next", "Focus next pane", "Active pane", new(Key.PageDown, Ctrl));
        yield return new(WorkspaceActionIds.PaneCycle, "previous", "Focus previous pane", "Active pane", new(Key.PageUp, Ctrl));
        yield return new(WorkspaceActionIds.PaneZoom, null, "Zoom pane", "Active pane", new(Key.Z, CtrlShift));
        yield return new(WorkspaceActionIds.PaneEqualize, null, "Make panes equal", "Active pane", null);
        yield return new(WorkspaceActionIds.TextSize, "increase", "Increase terminal text size", "Terminal", new(Key.OemPlus, Ctrl));
        yield return new(WorkspaceActionIds.TextSize, "decrease", "Decrease terminal text size", "Terminal", new(Key.OemMinus, Ctrl));
        yield return new(WorkspaceActionIds.TextSize, "reset", "Reset terminal text size", "Terminal", new(Key.D0, Ctrl));
        yield return new(WorkspaceActionIds.ScrollBottom, null, "Scroll to bottom", "Terminal", null);

        // Listed, but not editable.
        yield return Fixed(WorkspaceActionIds.Home, null, "Home", "Anywhere", new(Key.H, CtrlShift));
        yield return Fixed("tab.next", null, "Next screen", "Anywhere", new(Key.Tab, Ctrl));
        yield return Fixed("tab.previous", null, "Previous screen", "Anywhere", new(Key.Tab, CtrlShift));
        yield return Fixed("overlay.dismiss", null, "Dismiss active overlay or return from tool", "Anywhere", new(Key.Escape));
        yield return Fixed("explorer.rename", null, "Rename selected item", "Explorer", new(Key.F2));
        yield return Fixed(WorkspaceActionIds.Find, null, "Find in terminal", "Terminal", new(Key.F, CtrlShift));
        yield return Fixed(WorkspaceActionIds.Copy, null, "Copy selection", "Terminal", new(Key.C, CtrlShift));
        yield return Fixed(WorkspaceActionIds.Copy, "selection", "Copy when text is selected", "Terminal", new(Key.C, Ctrl));
        yield return Fixed(WorkspaceActionIds.Paste, null, "Paste", "Terminal", new(Key.V, CtrlShift));
        yield return Fixed(WorkspaceActionIds.Paste, "insert", "Paste with Insert", "Terminal", new(Key.Insert, Shift));
        yield return Fixed("terminal.scroll", "up", "Scroll history up", "Terminal", new(Key.PageUp, Shift));
        yield return Fixed("terminal.scroll", "down", "Scroll history down", "Terminal", new(Key.PageDown, Shift));
        yield return Fixed(WorkspaceActionIds.PreviousPrompt, null, "Previous prompt", "Terminal", new(Key.Up, CtrlShift));
        yield return Fixed(WorkspaceActionIds.NextPrompt, null, "Next prompt", "Terminal", new(Key.Down, CtrlShift));
    }

    private static ShortcutAction Fixed(string id, string? variant, string title, string place, KeyChord chord) =>
        new(id, variant, title, place, chord, Editable: false);
}
