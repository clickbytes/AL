using System.Text;
using Avalonia.Input;

namespace AL.Desktop;

internal static class TerminalInput
{
    public const int PasteLimit = 8192;

    public static string CleanPaste(string text)
    {
        var clean = new StringBuilder();
        foreach (var rune in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').EnumerateRunes())
        {
            if (rune.Value == '\n' || !Rune.IsControl(rune))
                clean.Append(rune.ToString());
            else if (rune.Value == '\t')
                clean.Append("    ");
            if (clean.Length > PasteLimit)
                throw new InvalidOperationException("Paste exceeds the 8,192-character limit.");
        }
        return clean.ToString();
    }

    public static string? Encode(Key key, KeyModifiers modifiers, bool applicationCursor)
    {
        if (modifiers.HasFlag(KeyModifiers.Control) && !modifiers.HasFlag(KeyModifiers.Alt) && key is >= Key.A and <= Key.Z)
            return ((char)(key - Key.A + 1)).ToString();
        var cursorPrefix = applicationCursor ? "\u001bO" : "\u001b[";
        return key switch
        {
            Key.Enter => "\r",
            Key.Back => "\u007f",
            Key.Tab when modifiers.HasFlag(KeyModifiers.Shift) => "\u001b[Z",
            Key.Tab => "\t",
            Key.Escape => "\u001b",
            Key.Up => cursorPrefix + "A",
            Key.Down => cursorPrefix + "B",
            Key.Right => cursorPrefix + "C",
            Key.Left => cursorPrefix + "D",
            Key.Home => cursorPrefix + "H",
            Key.End => cursorPrefix + "F",
            Key.Insert => "\u001b[2~",
            Key.Delete => "\u001b[3~",
            Key.PageUp => "\u001b[5~",
            Key.PageDown => "\u001b[6~",
            Key.F1 => "\u001bOP",
            Key.F2 => "\u001bOQ",
            Key.F3 => "\u001bOR",
            Key.F4 => "\u001bOS",
            Key.F5 => "\u001b[15~",
            Key.F6 => "\u001b[17~",
            Key.F7 => "\u001b[18~",
            Key.F8 => "\u001b[19~",
            Key.F9 => "\u001b[20~",
            Key.F10 => "\u001b[21~",
            Key.F11 => "\u001b[23~",
            Key.F12 => "\u001b[24~",
            _ => null
        };
    }

    internal static TerminalTextSizeAction? TextSizeAction(Key key, KeyModifiers modifiers)
    {
        if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift) && key == Key.OemPlus)
            return TerminalTextSizeAction.Increase;
        if (modifiers != KeyModifiers.Control) return null;

        return key switch
        {
            Key.Add or Key.OemPlus => TerminalTextSizeAction.Increase,
            Key.Subtract or Key.OemMinus => TerminalTextSizeAction.Decrease,
            Key.D0 or Key.NumPad0 => TerminalTextSizeAction.Reset,
            _ => null
        };
    }

    internal static int ConsumeWheelSteps(double delta, ref double remainder)
    {
        remainder += delta;
        var steps = (int)Math.Truncate(remainder);
        remainder -= steps;
        return steps;
    }
}
