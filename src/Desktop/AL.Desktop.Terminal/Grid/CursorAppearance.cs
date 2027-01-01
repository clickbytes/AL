using AL.Session.Contracts;

namespace AL.Desktop;

internal enum CursorShape { Bar, Block, Underline }

/// <summary>The cursor that the person chose in Settings.</summary>
internal readonly record struct CursorPreference(CursorShape Shape, bool Blinks, bool ReducedEffects);

/// <summary>Which cursor one terminal draws. What a program asks for wins until it restores the default.</summary>
internal static class CursorAppearance
{
    internal static (CursorShape Shape, bool Blinks) Choose(CursorPreference preference, TerminalFrame? frame,
        bool focused, bool reducedEffects)
    {
        var requested = frame?.CursorStyle ?? 0;
        var shape = requested switch
        {
            1 or 2 => CursorShape.Block,
            3 or 4 => CursorShape.Underline,
            5 or 6 => CursorShape.Bar,
            _ => preference.Shape
        };
        var blinks = requested is >= 1 and <= 6 ? frame!.CursorBlinking : preference.Blinks;
        return (shape, blinks && focused && !reducedEffects && !preference.ReducedEffects);
    }
}
