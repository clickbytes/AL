using AL.Desktop;

internal static class PaletteStripeChecks
{
    internal static void Run()
    {
        foreach (var theme in TerminalTheme.All)
        {
            var colors = new ThemeColors(theme);
            foreach (var background in new[] { colors.Surface, colors.Field, colors.Hover, colors.Selected })
                foreach (var category in Enum.GetValues<PaletteCategory>())
                {
                    var stripe = colors.Stripe(PaletteStripe.Color(category));
                    var ratio = ThemeColors.Contrast(stripe, background);
                    if (ratio < 3)
                        throw new InvalidOperationException(
                            $"{theme.Name} {stripe} on {background} has contrast {ratio:F2} below 3.");
                }
        }
    }
}
