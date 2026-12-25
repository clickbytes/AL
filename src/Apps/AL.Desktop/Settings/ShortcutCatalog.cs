using Avalonia.Input;

namespace AL.Desktop;

/// <param name="Id">The ID of the palette command that the shortcut runs.</param>
internal sealed record ShortcutAction(string Id, string? Variant, string Title, string Scope, KeyChord? Default,
    bool Editable = true)
{
    internal string Key => Variant is null ? Id : $"{Id}:{Variant}";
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
        yield return new(WorkspaceActionIds.CommandConsole, null, CommandsPanel.ConsoleName, "Application", new(Key.Space, CtrlShift));
        yield return new(WorkspaceActionIds.CommandPalette, null, "Command palette", "Application", new(Key.P, CtrlShift));
        yield return new(WorkspaceActionIds.Settings, null, "Settings", "Application", new(Key.OemComma, Ctrl));
        yield return new(WorkspaceActionIds.AgentHistory, null, "Agent history", "Application", new(Key.Y, CtrlShift));
        yield return new(WorkspaceActionIds.AgentNextWaiting, null, "Go to the next waiting agent", "Workspace", new(Key.A, CtrlShift));
        yield return new(WorkspaceActionIds.NewScreen, null, "New screen", "Workspace", new(Key.T, CtrlShift));
        for (var number = 1; number <= 9; number++)
            yield return new(WorkspaceActionIds.ScreenSelect, $"{number}", $"Screen {number}", "Workspace",
                new(Key.D0 + number, Ctrl | Alt));
        yield return new(WorkspaceActionIds.Explorer, null, "Explorer", "Workspace", new(Key.O, CtrlShift));
        yield return new(WorkspaceActionIds.Details, null, "Details", "Workspace", new(Key.I, CtrlShift));
        yield return new(WorkspaceActionIds.FullScreen, null, "Full screen", "Workspace", new(Key.F11));
        yield return new(WorkspaceActionIds.NewSession, null, "New session", "Session", new(Key.N, CtrlShift));
        yield return new(WorkspaceActionIds.PaneSplitRight, null, "Split right", "Pane", new(Key.OemPlus, AltShift));
        yield return new(WorkspaceActionIds.PaneSplitDown, null, "Split down", "Pane", new(Key.OemMinus, AltShift));
        yield return new(WorkspaceActionIds.PaneClose, null, "Close pane", "Pane", new(Key.W, CtrlShift));
        foreach (var (variant, key) in new[] { ("left", Key.Left), ("right", Key.Right), ("up", Key.Up), ("down", Key.Down) })
        {
            yield return new(WorkspaceActionIds.PaneFocus, variant, $"Focus pane {variant}", "Pane", new(key, Alt));
            yield return new(WorkspaceActionIds.PaneResize, variant, $"Resize pane {variant}", "Pane", new(key, AltShift));
        }
        yield return new(WorkspaceActionIds.PaneZoom, null, "Zoom pane", "Pane", new(Key.Z, CtrlShift));
        yield return new(WorkspaceActionIds.PaneEqualize, null, "Equalize splits", "Pane", null);
        yield return new(WorkspaceActionIds.TextSize, "increase", "Increase terminal text size", "Terminal", new(Key.OemPlus, Ctrl));
        yield return new(WorkspaceActionIds.TextSize, "decrease", "Decrease terminal text size", "Terminal", new(Key.OemMinus, Ctrl));
        yield return new(WorkspaceActionIds.TextSize, "reset", "Reset terminal text size", "Terminal", new(Key.D0, Ctrl));
        yield return new(WorkspaceActionIds.ScrollBottom, null, "Scroll to bottom", "Terminal", null);

        // Listed, but not editable.
        yield return Fixed(WorkspaceActionIds.Home, null, "AL Home", "Application", new(Key.H, CtrlShift));
        yield return Fixed("tab.next", null, "Next tab", "Workspace", new(Key.Tab, Ctrl));
        yield return Fixed("tab.previous", null, "Previous tab", "Workspace", new(Key.Tab, CtrlShift));
        yield return Fixed("overlay.dismiss", null, "Dismiss active overlay or return from tool", "Workspace", new(Key.Escape));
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

    private static ShortcutAction Fixed(string id, string? variant, string title, string scope, KeyChord chord) =>
        new(id, variant, title, scope, chord, Editable: false);
}
