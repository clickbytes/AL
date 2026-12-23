using AL.Desktop;
using Avalonia.Input;

internal static class KeyEncoderChecks
{
    private const KeyModifiers None = KeyModifiers.None, Shift = KeyModifiers.Shift, Alt = KeyModifiers.Alt,
        Ctrl = KeyModifiers.Control;
    private const string Csi = "\u001b[", Ss3 = "\u001bO", Esc = "\u001b";

    internal static void Run()
    {
        KeyModifiers[] all = [None, Shift, Alt, Shift | Alt, Ctrl, Shift | Ctrl, Alt | Ctrl, Shift | Alt | Ctrl];
        // m = 1 + shift 1 + alt 2 + ctrl 4, the same in both modes.
        for (var index = 1; index < all.Length; index++)
        {
            var keys = all[index];
            var m = index + 1;
            foreach (var flags in new[] { 0, 1 })
            {
                foreach (var (key, final) in new[] { (Key.Up, "A"), (Key.Down, "B"), (Key.Right, "C"), (Key.Left, "D"),
                    (Key.Home, "H"), (Key.End, "F"), (Key.F1, "P"), (Key.F2, "Q"), (Key.F4, "S") })
                {
                    if (key == Key.F4 && keys is Alt or (Shift | Alt)) continue;
                    Both(key, keys, $"{Csi}1;{m}{final}", flags);
                }
                foreach (var (key, number) in new[] { (Key.Insert, 2), (Key.Delete, 3), (Key.PageUp, 5), (Key.PageDown, 6),
                    (Key.F5, 15), (Key.F6, 17), (Key.F7, 18), (Key.F8, 19), (Key.F9, 20), (Key.F10, 21),
                    (Key.F11, 23), (Key.F12, 24) })
                    Both(key, keys, $"{Csi}{number};{m}~", flags);
            }
            Both(Key.F3, keys, $"{Csi}1;{m}R", 0);
            Both(Key.F3, keys, $"{Csi}13;{m}~", 1);
            Both(Key.Enter, keys, $"{Csi}13;{m}u", 1);
            Both(Key.Tab, keys, $"{Csi}9;{m}u", 1);
            Both(Key.Back, keys, $"{Csi}127;{m}u", 1);
            Both(Key.Escape, keys, $"{Csi}27;{m}u", 1);
        }

        // Unmodified keys: the cursor keys follow the application cursor mode in both modes.
        foreach (var flags in new[] { 0, 1 })
        {
            foreach (var (key, final) in new[] { (Key.Up, "A"), (Key.Down, "B"), (Key.Right, "C"), (Key.Left, "D"),
                (Key.Home, "H"), (Key.End, "F") })
            {
                Equal(Csi + final, key, None, false, flags);
                Equal(Ss3 + final, key, None, true, flags);
            }
            foreach (var (key, text) in new[] { (Key.Enter, "\r"), (Key.Tab, "\t"), (Key.Back, "\u007f"),
                (Key.F1, Ss3 + "P"), (Key.F2, Ss3 + "Q"), (Key.F3, Ss3 + "R"), (Key.F4, Ss3 + "S"),
                (Key.Insert, Csi + "2~"), (Key.Delete, Csi + "3~"), (Key.PageUp, Csi + "5~"), (Key.PageDown, Csi + "6~"),
                (Key.F5, Csi + "15~"), (Key.F12, Csi + "24~") })
                Both(key, None, text, flags);
        }
        Both(Key.Escape, None, Esc, 0);
        Both(Key.Escape, None, Csi + "27u", 1);

        // Legacy, as Windows Terminal sends it.
        Both(Key.Enter, Shift, "\r", 0);
        Both(Key.Enter, Ctrl, "\r", 0);
        Both(Key.Enter, Alt, Esc + "\r", 0);
        // A console that takes Windows key events learns the modifiers of Enter, unless the program uses CSI u.
        foreach (var (keys, character, state) in new[] { (Shift, 13, 16), (Ctrl, 10, 8), (Alt, 13, 2), (Ctrl | Shift, 10, 24) })
            Text($"{Csi}13;28;{character};1;{state};1_{Csi}13;28;{character};0;{state};1_",
                KeyEncoder.Encode(Key.Enter, keys, false, 0, windowsKeys: true));
        Text("\r", KeyEncoder.Encode(Key.Enter, None, false, 0, windowsKeys: true));
        Text(Csi + "13;2u", KeyEncoder.Encode(Key.Enter, Shift, false, 1, windowsKeys: true));
        Text("\u0001", KeyEncoder.Encode(Key.A, Ctrl, false, 0, windowsKeys: true));
        Both(Key.Tab, Shift, Csi + "Z", 0);
        Both(Key.Back, Ctrl, "\b", 0);
        Both(Key.Back, Alt, Esc + "\u007f", 0);
        Both(Key.Escape, Shift, Esc, 0);
        Both(Key.Space, Ctrl, "\0", 0);
        Both(Key.Space, Ctrl, Csi + "32;5u", 1);
        Both(Key.A, Ctrl, "\u0001", 0);
        Both(Key.Z, Ctrl | Shift, "\u001a", 0);
        Both(Key.A, Ctrl, Csi + "97;5u", 1);
        Both(Key.Z, Ctrl | Shift, Csi + "122;6u", 1);
        Both(Key.C, Ctrl, "\u0003", 0);
        Both(Key.C, Ctrl, "\u0003", 1);
        Both(Key.B, Alt, Esc + "b", 0);
        Both(Key.B, Alt | Shift, Esc + "B", 0);
        Both(Key.B, Alt, Csi + "98;3u", 1);
        Both(Key.B, Alt | Shift, Csi + "98;4u", 1);
        Both(Key.D1, Alt, Esc + "1", 0);
        Both(Key.D1, Alt, Csi + "49;3u", 1);
        Both(Key.D1, Ctrl, Csi + "49;5u", 1);
        Both(Key.D1, Alt | Shift, null, 0);
        Both(Key.D1, Ctrl, null, 0);
        Both(Key.Enter, Shift, Csi + "13;2u", 31);
        Both(Key.Enter, Shift, "\r", 30);

        // Text stays text: typed keys, numpad, OEM keys, dead keys, and everything AltGr can type.
        foreach (var flags in new[] { 0, 1 })
        {
            foreach (var key in new[] { Key.A, Key.D2, Key.Space, Key.OemPeriod, Key.OemOpenBrackets, Key.NumPad1,
                Key.Add, Key.DeadCharProcessed, Key.ImeProcessed, Key.LeftAlt })
            {
                Both(key, None, null, flags);
                Both(key, Shift, null, flags);
                Both(key, Ctrl | Alt, null, flags);
                Both(key, Ctrl | Alt | Shift, null, flags);
            }
            // Alt+numpad enters a character by its code.
            Both(Key.NumPad1, Alt, null, flags);
            Both(Key.OemPeriod, Alt, null, flags);
            Both(Key.F4, Alt, null, flags);
            Both(Key.F4, Alt | Shift, null, flags);
            Both(Key.Space, Alt, null, flags);
            Both(Key.Space, Alt | Shift, null, flags);
        }
        Console.WriteLine("PASS key encoding: xterm and kitty disambiguate forms, AltGr and window keys left alone");
    }

    private static void Both(Key key, KeyModifiers modifiers, string? expected, int flags)
    {
        Equal(expected, key, modifiers, false, flags);
        Equal(expected, key, modifiers, true, flags);
    }

    private static void Equal(string? expected, Key key, KeyModifiers modifiers, bool application, int flags)
    {
        var actual = KeyEncoder.Encode(key, modifiers, application, flags);
        if (actual != expected)
            throw new InvalidOperationException($"{modifiers} {key}, flags {flags}, application {application}: " +
                $"expected {Show(expected)}, received {Show(actual)}.");
    }

    private static void Text(string expected, string? actual)
    {
        if (actual != expected) throw new InvalidOperationException($"expected {Show(expected)}, received {Show(actual)}.");
    }

    private static string Show(string? text) => text?.Replace("\u001b", "ESC") ?? "nothing";
}
