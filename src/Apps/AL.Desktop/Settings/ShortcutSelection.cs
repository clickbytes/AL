using Avalonia.Input;

namespace AL.Desktop;

internal readonly record struct ShortcutSelection(Key? Commands, Key? Palette)
{
    internal bool HasConflict => Commands is not null && Commands == Palette;

    internal static int IndexOf(Key? key)
    {
        var keys = DesktopPreferences.ShortcutKeys;
        for (var index = 0; index < keys.Count; index++)
            if (keys[index] == key) return index;
        return -1;
    }

    internal static ShortcutSelection? FromIndices(int commands, int palette)
    {
        var keys = DesktopPreferences.ShortcutKeys;
        if (commands < 0 || commands >= keys.Count || palette < 0 || palette >= keys.Count)
            return null;
        return new ShortcutSelection(keys[commands], keys[palette]);
    }

    internal DesktopPreferences ApplyChanges(ShortcutSelection original, DesktopPreferences current)
    {
        // A disabled shortcut is a real selection. Compare each value with the dialog's initial value.
        var merged = new ShortcutSelection(
            Commands == original.Commands ? current.CommandsShortcut : Commands,
            Palette == original.Palette ? current.PaletteShortcut : Palette);
        if (merged.HasConflict)
            throw new InvalidOperationException("Another window changed the shortcuts. Choose different shortcuts and retry.");
        return current with { CommandsShortcut = merged.Commands, PaletteShortcut = merged.Palette };
    }
}
