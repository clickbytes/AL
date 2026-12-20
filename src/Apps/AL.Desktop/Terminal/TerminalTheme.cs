namespace AL.Desktop;

internal sealed record TerminalTheme(string Name, string Background, string Surface,
    string Text, string Muted, string Accent, string Selected, string Border, bool IsLight = false)
{
    public static TerminalTheme Carbon { get; } =
        new("Carbon", "#15191F", "#202630", "#CDD8E3", "#9AA9B9", "#91DEC5", "#334D67", "#384554");

    public static IReadOnlyList<TerminalTheme> All { get; } = Array.AsReadOnly<TerminalTheme>(
    [
        Carbon,
        new("Midnight", "#11182A", "#1B2740", "#DCE7FF", "#A2B3D3", "#A1BBFF", "#304572", "#415784"),
        new("Arctic", "#EEF5F8", "#DDEAF1", "#182D3B", "#4C6475", "#005C78", "#C0DCE9", "#819FAD", IsLight: true),
        new("Forest", "#121D18", "#1E2D25", "#DAE9DC", "#A8BEAE", "#9FE0AA", "#335A40", "#4B6555"),
        new("Ember", "#241917", "#342420", "#F5DED5", "#C6A99D", "#FFB28C", "#613C31", "#765347"),
        new("Paper", "#F8F3E9", "#EDE4D3", "#30271E", "#665749", "#8B421F", "#E8CCAB", "#A99A86", IsLight: true),
        new("Contrast", "#000000", "#151515", "#FFFFFF", "#D5D5D5", "#FFEA00", "#383838", "#BBBBBB"),
        new("OLED", "#000000", "#10141A", "#E2E9F1", "#A6B2C2", "#89E3FC", "#183643", "#3A4B5A"),
    ]);
}
