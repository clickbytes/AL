using AL.Desktop;
using Avalonia.Media;

internal static class ThemeColorChecks
{
    internal static void Run()
    {
        if (ThemeColors.Contrast(Colors.Black, Colors.White) != 21)
            throw new InvalidOperationException("Invalid black/white contrast.");

        foreach (var theme in TerminalTheme.All)
        {
            var colors = new ThemeColors(theme);
            void Expect(Color foreground, Color background, double minimum)
            {
                var ratio = ThemeColors.Contrast(foreground, background);
                if (ratio < minimum)
                    throw new InvalidOperationException($"{theme.Name} {foreground} on {background} has contrast {ratio:F2} below {minimum}.");
            }

            if (colors.Field == colors.Surface || colors.Field == colors.Hover)
                throw new InvalidOperationException($"Indistinct input states in {theme.Name}.");
            Expect(colors.Focus, Color.Parse(theme.Background), 3);
            Expect(colors.Warning, colors.Surface, 4.5);
            Expect(colors.Danger, colors.Surface, 4.5);
            Expect(colors.OnDanger, colors.Danger, 4.5);
            if (theme.IsLight != (theme.Name is "Arctic" or "Paper"))
                throw new InvalidOperationException($"Unexpected light theme mode for {theme.Name}.");
            foreach (var background in new[] { colors.Surface, colors.Field, colors.Hover, colors.Selected })
            {
                Expect(colors.Text, background, 4.5);
                Expect(colors.Secondary, background, 4.5);
                Expect(colors.Detail, background, 4.5);
                Expect(colors.Focus, background, 3);
                // A mark without an accent of its own, and one with an accent that no theme holds.
                Expect(colors.Stripe(null), background, 3);
                Expect(colors.Stripe("#808080"), background, 3);
            }
        }
        Console.WriteLine($"PASS contrast of the colors of {TerminalTheme.All.Count} themes");
    }
}
