using Avalonia.Input;

namespace AL.Desktop;

/// <summary>A key with its modifiers, written as "Alt+Shift+Plus".</summary>
internal readonly record struct KeyChord
{
    // Written first to last.
    private static readonly (KeyModifiers Modifier, string Name)[] ModifierNames =
        [(KeyModifiers.Control, "Ctrl"), (KeyModifiers.Alt, "Alt"), (KeyModifiers.Shift, "Shift"), (KeyModifiers.Meta, "Win")];

    private static readonly (Key Key, string Name)[] KeyNames =
    [
        (Key.OemPlus, "Plus"), (Key.OemMinus, "Minus"), (Key.OemComma, "Comma"), (Key.OemPeriod, "Period"),
        (Key.D0, "0"), (Key.D1, "1"), (Key.D2, "2"), (Key.D3, "3"), (Key.D4, "4"), (Key.D5, "5"), (Key.D6, "6"),
        (Key.D7, "7"), (Key.D8, "8"), (Key.D9, "9"), (Key.Enter, "Enter"), (Key.PageUp, "PageUp"),
        (Key.PageDown, "PageDown"), (Key.Escape, "Esc"), (Key.Back, "Backspace"), (Key.OemSemicolon, "Semicolon"),
        (Key.OemQuestion, "Slash"), (Key.OemTilde, "Backtick"), (Key.OemOpenBrackets, "["),
        (Key.OemCloseBrackets, "]"), (Key.OemPipe, "Backslash"), (Key.OemQuotes, "Quote")
    ];

    internal KeyChord(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Key = Normalize(key);
        Modifiers = modifiers;
    }

    internal Key Key { get; }
    internal KeyModifiers Modifiers { get; }

    /// <summary>Windows closes a window with Alt+F4 and opens its menu with Alt+Space.</summary>
    internal bool IsReserved => Modifiers == KeyModifiers.Alt && Key is Key.F4 or Key.Space;

    /// <summary>
    /// A person can assign a chord with Ctrl or Alt, or a function key, that Windows does not keep. Other keys type
    /// text.
    /// </summary>
    internal bool IsAssignable => !IsReserved && Key is not (Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or
            Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) &&
        ((Modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0 || Key is >= Key.F1 and <= Key.F24);

    internal static KeyChord? Parse(string text)
    {
        var parts = text.Split('+');
        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            var found = Array.Find(ModifierNames, item => item.Name == part);
            if (found.Name is null || modifiers.HasFlag(found.Modifier)) return null;
            modifiers |= found.Modifier;
        }
        var name = parts[^1];
        if (Array.Find(KeyNames, item => item.Name == name) is { Name: not null } named)
            return new(named.Key, modifiers);
        // Enum.TryParse would also read a number.
        return name.Length > 0 && char.IsAsciiLetter(name[0]) && Enum.TryParse<Key>(name, out var key) &&
            Enum.IsDefined(key) && key != Key.None ? new(key, modifiers) : null;
    }

    public override string ToString()
    {
        var key = Key;
        var modifiers = Modifiers;
        var name = Array.Find(KeyNames, item => item.Key == key).Name ?? key.ToString();
        return string.Join('+', ModifierNames.Where(item => modifiers.HasFlag(item.Modifier))
            .Select(item => item.Name).Append(name));
    }

    // The number pad means the same as the main keys.
    private static Key Normalize(Key key) => key switch
    {
        Key.Add => Key.OemPlus,
        Key.Subtract => Key.OemMinus,
        >= Key.NumPad0 and <= Key.NumPad9 => Key.D0 + (key - Key.NumPad0),
        _ => key
    };
}
