namespace AL.Desktop;

/// <summary>The color that marks a group of commands in the palette.</summary>
internal static class PaletteStripe
{
    /// <summary>Null for a group without a color of its own.</summary>
    internal static string? Color(PaletteCategory category) => category switch
    {
        PaletteCategory.App => "#568DD0",
        PaletteCategory.Session => "#459C84",
        PaletteCategory.Screen => "#8C75CF",
        PaletteCategory.Pane => "#C88B3D",
        PaletteCategory.Terminal => "#C7697D",
        PaletteCategory.Window => "#509BAE",
        PaletteCategory.Dev => "#D4A72C",
        _ => null
    };
}
