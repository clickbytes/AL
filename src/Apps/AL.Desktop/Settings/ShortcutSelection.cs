using Avalonia.Input;

namespace AL.Desktop;

internal readonly record struct ShortcutSelection(Key? Commands, Key? Palette, Key? Left = null, Key? Right = null,
    Key? Up = null, Key? Down = null, Key? Zoom = null, Key? Equalize = null,
    Key? ZoomIn = null, Key? ZoomOut = null, Key? ZoomReset = null,
    Key? SplitRight = null, Key? SplitDown = null, Key? NewSession = null, Key? ScrollBottom = null,
    Key? NextWaiting = null, Key? History = null)
{
    internal static readonly (string Name, string? Id, string? Variant)[] Actions =
    [
        (CommandsPanel.ConsoleName, null, null), ("Command palette", null, null),
        ("Focus left", WorkspaceActionIds.PaneFocus, "left"), ("Focus right", WorkspaceActionIds.PaneFocus, "right"),
        ("Focus up", WorkspaceActionIds.PaneFocus, "up"), ("Focus down", WorkspaceActionIds.PaneFocus, "down"),
        ("Zoom / restore pane", WorkspaceActionIds.PaneZoom, null), ("Equalize splits", WorkspaceActionIds.PaneEqualize, null),
        ("Increase terminal text size", null, "zoom-in"), ("Decrease terminal text size", null, "zoom-out"),
        ("Reset terminal text size", null, "zoom-reset"),
        ("Split right", "pane.split.right", null), ("Split down", "pane.split.down", null),
        ("New session", "session.new", null), ("Scroll to bottom", "terminal.bottom", null),
        ("Go to the next waiting agent", WorkspaceActionIds.AgentNextWaiting, null),
        ("Agent history", WorkspaceActionIds.AgentHistory, null)
    ];

    internal static ShortcutSelection From(DesktopPreferences p)
    {
        var selection = new ShortcutSelection(p.CommandsShortcut, p.PaletteShortcut,
            p.FocusLeft, p.FocusRight, p.FocusUp, p.FocusDown, p.ZoomPane, p.EqualizePanes,
            p.ZoomInShortcut, p.ZoomOutShortcut, p.ZoomResetShortcut,
            p.SplitRightShortcut, p.SplitDownShortcut, p.NewSessionShortcut, p.ScrollBottomShortcut,
            p.NextWaitingShortcut, p.AgentHistoryShortcut);
        // A file from before an action may already use its default key. That must not make the file invalid.
        var keys = selection.Keys;
        foreach (var (index, fallback) in new[]
        {
            (15, DesktopPreferences.Default.NextWaitingShortcut), (16, DesktopPreferences.Default.AgentHistoryShortcut)
        })
            if (keys[index] == fallback &&
                keys.Where((_, other) => other != index && !IsTerminalTextAction(other)).Contains(fallback))
                keys[index] = null;
        return FromKeys(keys);
    }

    internal Key?[] Keys => [Commands, Palette, Left, Right, Up, Down, Zoom, Equalize, ZoomIn, ZoomOut, ZoomReset,
        SplitRight, SplitDown, NewSession, ScrollBottom, NextWaiting, History];

    internal static string Describe(Key? key) => key is null ? "Disabled" : $"Ctrl+Shift+{key}";

    internal string? Conflict
    {
        get
        {
            var keys = Keys;
            for (var index = 0; index < keys.Length; index++)
            {
                if (keys[index] is not Key key) continue;
                for (var first = 0; first < index; first++)
                    if (keys[first] is Key previous && ModifierGroup(first) == ModifierGroup(index) &&
                        NormalizeKey(previous) == NormalizeKey(key))
                        return $"{Actions[first].Name} and {Actions[index].Name} both use {DescribeFor(first, previous)}.";
                if (!IsTerminalTextAction(index) && keys[index] is Key workspaceKey && ZoomIn is Key zoomIn &&
                    NormalizeKey(workspaceKey) == NormalizeKey(zoomIn) && zoomIn == Key.OemPlus)
                    return $"{Actions[index].Name} conflicts with {Actions[8].Name} when Shift is held.";
            }
            return null;
        }
    }

    internal bool HasConflict => Conflict is not null;
    internal bool IsValid => !HasConflict && Keys.All(DesktopPreferences.ShortcutKeys.Contains);

    internal static string DescribeFor(int index, Key? key) => key is null ? "Disabled" :
        IsTerminalTextAction(index) ? key switch
        {
            Key.OemPlus or Key.Add => "Ctrl++", Key.OemMinus or Key.Subtract => "Ctrl+-",
            Key.D0 or Key.NumPad0 => "Ctrl+0", _ => $"Ctrl+{key}"
        } : Describe(key);
    internal static bool IsTerminalTextAction(int index) => index is >= 8 and <= 10;
    private static int ModifierGroup(int index) => IsTerminalTextAction(index) ? 1 : 0;
    private static Key NormalizeKey(Key key) => key switch
    {
        Key.Add => Key.OemPlus, Key.Subtract => Key.OemMinus, Key.NumPad0 => Key.D0, _ => key
    };

    internal string TerminalTextShortcut(int index) => index switch
    {
        8 => DescribeFor(index, ZoomIn), 9 => DescribeFor(index, ZoomOut), 10 => DescribeFor(index, ZoomReset),
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    internal TerminalTextSizeAction? ResolveTerminalTextShortcut(Key key, KeyModifiers modifiers)
    {
        if (modifiers != KeyModifiers.Control)
            return key == Key.OemPlus && ZoomIn == key && modifiers == (KeyModifiers.Control | KeyModifiers.Shift)
                ? TerminalTextSizeAction.Increase : null;
        var normalized = NormalizeKey(key);
        if (ZoomIn == normalized) return TerminalTextSizeAction.Increase;
        if (ZoomOut == normalized) return TerminalTextSizeAction.Decrease;
        if (ZoomReset == normalized) return TerminalTextSizeAction.Reset;
        return null;
    }

    internal static int IndexOf(Key? key)
    {
        var keys = DesktopPreferences.ShortcutKeys;
        for (var index = 0; index < keys.Count; index++)
            if (keys[index] == key) return index;
        return -1;
    }

    internal static ShortcutSelection? FromIndices(params int[] indices)
    {
        var keys = DesktopPreferences.ShortcutKeys;
        if (indices.Length is not (2 or 8 or 11 or 15 or 16 or 17) || indices.Any(i => i < 0 || i >= keys.Count))
            return null;
        var result = new Key?[17];
        for (var i = 0; i < indices.Length; i++) result[i] = keys[indices[i]];
        return FromKeys(result);
    }

    private static ShortcutSelection FromKeys(Key?[] values) => new(values[0], values[1], values[2], values[3],
        values[4], values[5], values[6], values[7], values.ElementAtOrDefault(8), values.ElementAtOrDefault(9),
        values.ElementAtOrDefault(10), values.ElementAtOrDefault(11), values.ElementAtOrDefault(12),
        values.ElementAtOrDefault(13), values.ElementAtOrDefault(14), values.ElementAtOrDefault(15),
        values.ElementAtOrDefault(16));

    internal DesktopPreferences ApplyChanges(ShortcutSelection original, DesktopPreferences current)
    {
        // A disabled shortcut is a real selection. Compare each value with the dialog's initial value.
        var before = original.Keys;
        var values = Keys;
        var latest = From(current).Keys;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] == before[i]) values[i] = latest[i];
            else if (latest[i] != before[i] && values[i] != latest[i])
                throw new InvalidOperationException($"Another window changed {Actions[i].Name}. Reopen settings and retry.");
        }
        var merged = FromKeys(values);
        if (merged.Conflict is { } conflict) throw new InvalidOperationException(conflict);
        return current with
        {
            CommandsShortcut = merged.Commands, PaletteShortcut = merged.Palette, FocusLeft = merged.Left,
            FocusRight = merged.Right, FocusUp = merged.Up, FocusDown = merged.Down,
            ZoomPane = merged.Zoom, EqualizePanes = merged.Equalize,
            ZoomInShortcut = merged.ZoomIn, ZoomOutShortcut = merged.ZoomOut, ZoomResetShortcut = merged.ZoomReset,
            SplitRightShortcut = merged.SplitRight, SplitDownShortcut = merged.SplitDown,
            NewSessionShortcut = merged.NewSession, ScrollBottomShortcut = merged.ScrollBottom,
            NextWaitingShortcut = merged.NextWaiting, AgentHistoryShortcut = merged.History
        };
    }
}
