using Avalonia.Input;

namespace AL.Desktop;

/// <summary>
/// The bytes of a key press that types no text: xterm forms, or CSI u once the program has set the kitty
/// "disambiguate" flag. Null leaves the key to text input or to Windows.
/// </summary>
/// <remarks>The <c>character</c> argument tells what the key types in the active layout, without or with Shift.</remarks>
internal static class KeyEncoder
{
    private const int Disambiguate = 1;
    private const string Escape = "\u001b";
    private const string Csi = "\u001b[";

    internal static string? Encode(Key key, KeyModifiers modifiers, bool applicationCursor, int keyboard = 0,
        bool windowsKeys = false, Func<bool, char?>? character = null)
    {
        var shift = modifiers.HasFlag(KeyModifiers.Shift);
        var alt = modifiers.HasFlag(KeyModifiers.Alt);
        var control = modifiers.HasFlag(KeyModifiers.Control);
        // Alt+F4 and Alt+Space belong to the window.
        if (alt && !control && key is Key.F4 or Key.Space) return null;
        var extended = (keyboard & Disambiguate) != 0;
        var modifier = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (control ? 4 : 0);
        return key switch
        {
            // Only a Windows key event tells a console program such as Codex or PowerShell which modifiers Enter had.
            Key.Enter when !extended && windowsKeys && modifier > 1 => WindowsEnter(),
            Key.Enter => Control(13, "\r"),
            Key.Tab => Control(9, shift ? Csi + "Z" : "\t"),
            // Ctrl+Backspace is BS in Windows Terminal.
            Key.Back => Control(127, control ? "\b" : "\u007f"),
            Key.Escape => extended ? Unicode(27) : Escape,
            // AltGr is Control+Alt, so such a press can still type a character.
            Key.Space when !(control && alt) => control ? extended ? Unicode(32) : "\0" : null,
            // Programs read both forms, and only this one stops a command after a program left its keyboard mode on.
            Key.C when control && !alt && !shift => "\u0003",
            >= Key.A and <= Key.Z when !(control && alt) => Letter('a' + (key - Key.A)),
            >= Key.D0 and <= Key.D9 when !(control && alt) => Digit('0' + (key - Key.D0)),
            _ when UsSymbols(key) is { } us && (control ^ alt) => Symbol(us),
            Key.Up => Cursor('A'),
            Key.Down => Cursor('B'),
            Key.Right => Cursor('C'),
            Key.Left => Cursor('D'),
            Key.Home => Cursor('H'),
            Key.End => Cursor('F'),
            Key.Insert => Tilde(2),
            Key.Delete => Tilde(3),
            Key.PageUp => Tilde(5),
            Key.PageDown => Tilde(6),
            Key.F1 => Function('P'),
            Key.F2 => Function('Q'),
            // CSI R is also the cursor position report, so kitty sends F3 as CSI 13~.
            Key.F3 => extended && modifier > 1 ? Tilde(13) : Function('R'),
            Key.F4 => Function('S'),
            Key.F5 => Tilde(15),
            Key.F6 => Tilde(17),
            Key.F7 => Tilde(18),
            Key.F8 => Tilde(19),
            Key.F9 => Tilde(20),
            Key.F10 => Tilde(21),
            Key.F11 => Tilde(23),
            Key.F12 => Tilde(24),
            _ => null
        };

        string Unicode(int code) => modifier == 1 ? $"{Csi}{code}u" : $"{Csi}{code};{modifier}u";

        // Virtual key; scan code; character; down; control key state; repeat count.
        string WindowsEnter()
        {
            var state = (shift ? 0x10 : 0) | (control ? 0x08 : 0) | (alt ? 0x02 : 0);
            var character = control ? 10 : 13;
            return $"{Csi}13;28;{character};1;{state};1_{Csi}13;28;{character};0;{state};1_";
        }

        // Enter, Tab and Backspace stay legacy without modifiers, so a shell stays usable after a crash.
        string Control(int code, string legacy) => extended && modifier > 1 ? Unicode(code)
            : alt ? Escape + legacy : legacy;

        string? Letter(int code)
        {
            if (extended) return control || alt ? Unicode(code) : null;
            if (control) return ((char)(code - 'a' + 1)).ToString();
            return alt ? Escape + (char)(shift ? char.ToUpperInvariant((char)code) : code) : null;
        }

        // Legacy Alt sends a shifted digit as nothing: only CSI u can carry Shift.
        string? Digit(int code)
        {
            if (extended) return control || alt ? Unicode(code) : null;
            // A layout can type '_' or '@' on a digit key. Without a code for what it types, the digit counts.
            if (control) return shift ? ControlCode(Latin(true, ")!@#$%^&*("[code - '0']))
                : ControlCode(Latin(false, (char)code)) ?? ControlCode((char)code);
            return alt && !shift ? Escape + (char)code : null;
        }

        // A punctuation key moves between layouts, so the character that it types decides.
        string? Symbol((char Plain, char Shifted) us)
        {
            // CSI u names the key by its character without Shift.
            if (extended) return Unicode(character?.Invoke(false) ?? us.Plain);
            var fallback = shift ? us.Shifted : us.Plain;
            return control ? ControlCode(Latin(shift, fallback)) : Escape + (character?.Invoke(shift) ?? fallback);
        }

        // Control codes exist for ASCII only. A layout without it keeps the codes of the US keys.
        char Latin(bool shifted, char fallback) =>
            character?.Invoke(shifted) is { } typed && char.IsAscii(typed) ? typed : fallback;

        string Cursor(char final) => modifier > 1 ? $"{Csi}1;{modifier}{final}"
            : (applicationCursor ? "\u001bO" : Csi) + final;

        string Function(char final) => modifier > 1 ? $"{Csi}1;{modifier}{final}" : "\u001bO" + final;

        string Tilde(int number) => modifier > 1 ? $"{Csi}{number};{modifier}~" : $"{Csi}{number}~";
    }

    private static string? ControlCode(char typed) => typed switch
    {
        '@' or '2' => "\0",
        '[' => Escape,
        '\\' => "\u001c",
        ']' => "\u001d",
        '^' or '6' => "\u001e",
        '_' or '/' => "\u001f",
        _ => null
    };

    /// <summary>The punctuation keys, with what a US keyboard types on them.</summary>
    private static (char Plain, char Shifted)? UsSymbols(Key key) => key switch
    {
        Key.OemSemicolon => (';', ':'),
        Key.OemPlus => ('=', '+'),
        Key.OemComma => (',', '<'),
        Key.OemMinus => ('-', '_'),
        Key.OemPeriod => ('.', '>'),
        Key.OemQuestion => ('/', '?'),
        Key.OemTilde or Key.Oem8 => ('`', '~'),
        Key.OemOpenBrackets => ('[', '{'),
        Key.OemPipe or Key.OemBackslash => ('\\', '|'),
        Key.OemCloseBrackets => (']', '}'),
        Key.OemQuotes => ('\'', '"'),
        _ => null
    };
}
