namespace AL.Desktop;

internal sealed record TerminalTheme(string Name, string Background, string Surface,
    string Text, string Muted, string Accent, string Selected, string Border, bool IsLight = false)
{
    internal ThemeRoles Roles { get; } = ThemeRoleCatalog.For(Name);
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

internal sealed record ThemeRoles(
    string Text, string Caption, string Metadata, string OverlayBackground, string OverlayBorder,
    string OverlayShadow, string Focus, string TabCpuLow, string TabCpuMedium, string TabCpuHigh,
    string TabCpuCritical, string DefaultUiFamily, string DefaultTerminalFamily);

internal static class ThemeRoleCatalog
{
    internal static ThemeRoles For(string name) => name switch
    {
        "Carbon" => Roles("#CDD8E3", "#AAB8C7", "#91A0B1", "#202630", "#526171", "#000000", "#91DEC5", "#54B985", "#E6B84A", "#F0805A", "#FF5964"),
        "Midnight" => Roles("#DCE7FF", "#B4C4E4", "#9AAECD", "#1B2740", "#536A95", "#000000", "#A1BBFF", "#54B985", "#E6B84A", "#F0805A", "#FF5964"),
        "Arctic" => Roles("#182D3B", "#385365", "#506A7B", "#F5FAFC", "#819FAD", "#263B48", "#005C78", "#287D55", "#9A6A00", "#B34D2E", "#C42D3D"),
        "Forest" => Roles("#DAE9DC", "#B7CCBC", "#9CB6A3", "#1E2D25", "#4B6555", "#000000", "#9FE0AA", "#54B985", "#E6B84A", "#F0805A", "#FF5964"),
        "Ember" => Roles("#F5DED5", "#D6B8AC", "#BDA095", "#342420", "#765347", "#000000", "#FFB28C", "#54B985", "#E6B84A", "#F0805A", "#FF5964"),
        "Paper" => Roles("#30271E", "#55483D", "#706354", "#FFFDF8", "#A99A86", "#594B3E", "#8B421F", "#287D55", "#9A6A00", "#B34D2E", "#C42D3D"),
        "Contrast" => Roles("#FFFFFF", "#FFFFFF", "#E0E0E0", "#000000", "#FFFFFF", "#000000", "#FFEA00", "#00FF7F", "#FFFF00", "#FF8C00", "#FF4040"),
        "OLED" => Roles("#E2E9F1", "#BAC6D4", "#9AA8B8", "#10141A", "#3A4B5A", "#000000", "#89E3FC", "#54B985", "#E6B84A", "#F0805A", "#FF5964"),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    private static ThemeRoles Roles(string text, string caption, string metadata, string overlay, string border,
        string shadow, string focus, string low, string medium, string high, string critical) =>
        new(text, caption, metadata, overlay, border, shadow, focus, low, medium, high, critical, "Segoe UI", "Consolas");
}
