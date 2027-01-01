using System.Text;
using Avalonia.Input;

namespace AL.Desktop;

internal static class TerminalInput
{
    public const int PasteLimit = PasteParts.Limit;

    public static string CleanPaste(string text, bool bracketed = false)
    {
        var clean = new StringBuilder();
        foreach (var rune in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').EnumerateRunes())
        {
            if (rune.Value == '\n' || !Rune.IsControl(rune))
                clean.Append(rune.ToString());
            else if (rune.Value == '\t')
                clean.Append(bracketed ? "\t" : "    ");
            if (clean.Length > PasteLimit)
                throw new InvalidOperationException("Paste exceeds the 1 MiB character limit.");
        }
        return clean.ToString();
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
