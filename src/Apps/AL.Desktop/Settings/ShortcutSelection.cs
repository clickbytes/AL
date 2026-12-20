using Avalonia.Input;

namespace AL.Desktop;

internal readonly record struct ShortcutSelection(Key? Commands, Key? Palette, Key? Left = null, Key? Right = null,
    Key? Up = null, Key? Down = null, Key? Zoom = null, Key? Equalize = null)
{
    internal static readonly (string Name, string? Id, string? Variant)[] Actions =
    [
        ("AL commands", null, null), ("Command palette", null, null),
        ("Focus left", WorkspaceActionIds.PaneFocus, "left"), ("Focus right", WorkspaceActionIds.PaneFocus, "right"),
        ("Focus up", WorkspaceActionIds.PaneFocus, "up"), ("Focus down", WorkspaceActionIds.PaneFocus, "down"),
        ("Zoom / restore pane", WorkspaceActionIds.PaneZoom, null), ("Equalize splits", WorkspaceActionIds.PaneEqualize, null)
    ];

    internal static ShortcutSelection From(DesktopPreferences p) => new(p.CommandsShortcut, p.PaletteShortcut,
        p.FocusLeft, p.FocusRight, p.FocusUp, p.FocusDown, p.ZoomPane, p.EqualizePanes);

    internal Key?[] Keys => [Commands, Palette, Left, Right, Up, Down, Zoom, Equalize];

    internal static string Describe(Key? key) => key is null ? "Disabled" : $"Ctrl+Shift+{key}";

    internal string? Conflict
    {
        get
        {
            var keys = Keys;
            for (var index = 0; index < keys.Length; index++)
                if (keys[index] is Key key && Array.IndexOf(keys, key) is var first && first != index)
                    return $"{Actions[first].Name} and {Actions[index].Name} both use {Describe(key)}.";
            return null;
        }
    }

    internal bool HasConflict => Conflict is not null;
    internal bool IsValid => !HasConflict && Keys.All(DesktopPreferences.ShortcutKeys.Contains);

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
        if (indices.Length is not (2 or 8) || indices.Any(i => i < 0 || i >= keys.Count))
            return null;
        var result = new Key?[8];
        for (var i = 0; i < indices.Length; i++) result[i] = keys[indices[i]];
        return FromKeys(result);
    }

    private static ShortcutSelection FromKeys(Key?[] values) => new(values[0], values[1], values[2], values[3],
        values[4], values[5], values[6], values[7]);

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
            ZoomPane = merged.Zoom, EqualizePanes = merged.Equalize
        };
    }
}
