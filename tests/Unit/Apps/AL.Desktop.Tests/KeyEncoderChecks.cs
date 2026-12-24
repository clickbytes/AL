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
            Both(Key.F4, Alt, null, flags);
            Both(Key.F4, Alt | Shift, null, flags);
            Both(Key.Space, Alt, null, flags);
            Both(Key.Space, Alt | Shift, null, flags);
        }
        Punctuation();
        OtherLayouts();
        // Every layout types something on a digit key, and nothing on a modifier.
        if (KeyboardLayout.Character(Key.D1, false) is null || KeyboardLayout.Character(Key.LeftCtrl, false) is not null)
            throw new InvalidOperationException("Windows did not tell what a key types.");
        Console.WriteLine("PASS key encoding: xterm and kitty disambiguate forms, AltGr and window keys left alone");
    }

    // The US layout, which is also what an unknown character falls back to.
    private static void Punctuation()
    {
        // Ctrl with a key that has a control code: the key, whether Shift types its character, legacy and CSI u.
        foreach (var (key, shifted, code, unshifted) in new[]
        {
            (Key.OemOpenBrackets, false, Esc, '['), (Key.OemPipe, false, "\u001c", '\\'),
            (Key.OemBackslash, false, "\u001c", '\\'), (Key.OemCloseBrackets, false, "\u001d", ']'),
            (Key.D6, false, "\u001e", '6'), (Key.D6, true, "\u001e", '6'), (Key.OemMinus, true, "\u001f", '-'),
            (Key.OemQuestion, false, "\u001f", '/'), (Key.D2, false, "\0", '2'), (Key.D2, true, "\0", '2')
        })
        {
            var keys = shifted ? Ctrl | Shift : Ctrl;
            Both(key, keys, code, 0);
            Both(key, keys, $"{Csi}{(int)unshifted};{(shifted ? 6 : 5)}u", 1);
        }
        foreach (var (key, plain, upper) in new[]
        {
            (Key.OemSemicolon, ';', ':'), (Key.OemPlus, '=', '+'), (Key.OemComma, ',', '<'), (Key.OemMinus, '-', '_'),
            (Key.OemPeriod, '.', '>'), (Key.OemQuestion, '/', '?'), (Key.OemTilde, '`', '~'),
            (Key.OemOpenBrackets, '[', '{'), (Key.OemPipe, '\\', '|'), (Key.OemCloseBrackets, ']', '}'),
            (Key.OemQuotes, '\'', '"'), (Key.OemBackslash, '\\', '|')
        })
        {
            Both(key, Alt, Esc + plain, 0);
            Both(key, Alt | Shift, Esc + upper, 0);
            Both(key, Alt, $"{Csi}{(int)plain};3u", 1);
            Both(key, Alt | Shift, $"{Csi}{(int)plain};4u", 1);
            Both(key, Ctrl, $"{Csi}{(int)plain};5u", 1);
            foreach (var flags in new[] { 0, 1 })
            {
                Both(key, None, null, flags);
                Both(key, Shift, null, flags);
                Both(key, Ctrl | Alt, null, flags);
                Both(key, Ctrl | Alt | Shift, null, flags);
            }
        }
        // Keys without a control code send nothing in the legacy form.
        foreach (var key in new[] { Key.OemComma, Key.OemPeriod, Key.OemSemicolon, Key.OemQuotes })
            Both(key, Ctrl, null, 0);
        foreach (var key in new[] { Key.D2, Key.D6 })
            foreach (var flags in new[] { 0, 1 })
            {
                Both(key, Ctrl | Alt, null, flags);
                Both(key, Ctrl | Alt | Shift, null, flags);
            }
        foreach (var flags in new[] { 0, 1 })
            foreach (var key in new[] { Key.DeadCharProcessed, Key.ImeProcessed, Key.NumPad1, Key.Divide, Key.Decimal })
            {
                Both(key, Alt, null, flags);
                Both(key, Ctrl, null, flags);
            }
    }

    private static void OtherLayouts()
    {
        // German: the key of US ']' types '+', the key of US '/' types '#', the key of US '\' types '^'.
        Layout("\u001d", Key.OemPlus, Ctrl, ']', '}', 0);
        Layout(null, Key.OemQuestion, Ctrl, '#', '\'', 0);
        Layout("\u001e", Key.OemPipe, Ctrl, '^', '°', 0);
        Layout(Esc + "#", Key.OemQuestion, Alt, '#', '\'', 0);
        Layout($"{Csi}35;5u", Key.OemQuestion, Ctrl, '#', '\'', 1);
        Layout(Esc + "Ö", Key.OemTilde, Alt | Shift, 'ö', 'Ö', 0);
        Layout($"{Csi}246;4u", Key.OemTilde, Alt | Shift, 'ö', 'Ö', 1);
        // A layout without Latin letters on these keys keeps the control codes of the US keys.
        Layout(Esc, Key.OemOpenBrackets, Ctrl, 'х', 'Х', 0);
        Layout($"{Csi}1093;5u", Key.OemOpenBrackets, Ctrl, 'х', 'Х', 1);
        // AZERTY types other characters on the digit keys. Ctrl+2 and Ctrl+6 stay.
        Layout("\0", Key.D2, Ctrl, 'é', '2', 0);
        Layout("\u001e", Key.D6, Ctrl, '-', '6', 0);
        // A layout can type such a character on a digit key without Shift, as AZERTY types '_' on the 8 key.
        Layout("\u001f", Key.D8, Ctrl, '_', '8', 0);
        Layout("\u001e", Key.D9, Ctrl, '^', '9', 0);
        Layout("\0", Key.D0, Ctrl, '@', '0', 0);
        Layout("\u001c", Key.D7, Ctrl, '\\', '7', 0);
        Layout(Esc, Key.D5, Ctrl, '[', '5', 0);
        Layout("\u001d", Key.D4, Ctrl, ']', '4', 0);
        // AZERTY needs Shift for the digits themselves.
        Layout("\0", Key.D2, Ctrl | Shift, 'é', '2', 0);
        Layout("\u001e", Key.D6, Ctrl | Shift, '-', '6', 0);
        Layout(null, Key.D8, Ctrl | Shift, '_', '8', 0);
        // German Shift+2 types a quote.
        Layout(null, Key.D2, Ctrl | Shift, '2', '"', 0);
        // AltGr types text whatever the layout says.
        Layout(null, Key.OemPlus, Ctrl | Alt, ']', '}', 0);
    }

    private static void Layout(string? expected, Key key, KeyModifiers modifiers, char plain, char shifted, int flags) =>
        Text(expected, KeyEncoder.Encode(key, modifiers, false, flags, character: upper => upper ? shifted : plain));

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

    private static void Text(string? expected, string? actual)
    {
        if (actual != expected) throw new InvalidOperationException($"expected {Show(expected)}, received {Show(actual)}.");
    }

    private static string Show(string? text) => text?.Replace("\u001b", "ESC") ?? "nothing";
}
