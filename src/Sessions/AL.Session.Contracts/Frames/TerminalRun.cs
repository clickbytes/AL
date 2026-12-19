using System.Text.Json.Serialization;

namespace AL.Session.Contracts;

public enum TerminalDefaultColor
{
    None,
    Foreground,
    Background,
}

public sealed record TerminalRun(int Row, int Column, string Text, int Foreground, int Background, int Style = 0, int[]? CellWidths = null)
{
    // Bits 0–3 carry decorations. Bits 4–7 preserve default color roles in the existing wire field.
    private const int ForegroundShift = 4;
    private const int BackgroundShift = 6;
    private const int RoleMask = 3;

    [JsonIgnore]
    public TerminalDefaultColor ForegroundDefault => (TerminalDefaultColor)((Style >> ForegroundShift) & RoleMask);

    [JsonIgnore]
    public TerminalDefaultColor BackgroundDefault => (TerminalDefaultColor)((Style >> BackgroundShift) & RoleMask);

    public static int EncodeColorRoles(int style, TerminalDefaultColor foreground, TerminalDefaultColor background) =>
        style | ((int)foreground << ForegroundShift) | ((int)background << BackgroundShift);
}
