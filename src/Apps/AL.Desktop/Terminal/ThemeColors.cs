using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// Derived UI colors only. Terminal output retains its own ANSI/RGB colors.
internal sealed class ThemeColors(TerminalTheme theme)
{
    internal Color Surface { get; } = Color.Parse(theme.Surface);
    internal Color Selected { get; } = Color.Parse(theme.Selected);
    internal Color Text { get; } = Color.Parse(theme.Text);
    internal Color Focus
    {
        get
        {
            var accent = Color.Parse(theme.Accent);
            var background = Color.Parse(theme.Background);
            return Readable(accent, 3, Surface, background);
        }
    }
    internal Color Warning => Readable(Color.Parse(theme.IsLight ? "#715006" : "#EBC46B"), 4.5, Surface, Hover);
    internal Color Danger => Readable(Color.Parse(theme.IsLight ? "#893A26" : "#FFB399"), 4.5, Surface, Hover);
    internal Color OnDanger => Contrast(Colors.White, Danger) >= Contrast(Colors.Black, Danger) ? Colors.White : Colors.Black;
    internal Color Field => FieldFor(Surface);
    internal Color Hover => Blend(Field, Text, 0.045);
    internal Color Secondary => Readable(Color.Parse(theme.Muted), 4.5, Selected, Hover);
    internal Color Detail => Readable(Focus, 4.5, Selected, Hover);

    internal Color Stripe(PaletteCategory category)
    {
        var source = Color.Parse(category switch
        {
            PaletteCategory.App => "#568DD0",
            PaletteCategory.Session => "#459C84",
            PaletteCategory.Screen => "#8C75CF",
            PaletteCategory.Pane => "#C88B3D",
            PaletteCategory.Terminal => "#C7697D",
            PaletteCategory.Window => "#509BAE",
            PaletteCategory.Dev => "#D4A72C",
            _ => theme.Accent
        });
        return Readable(Blend(source, Focus, 0.12), 3, Selected, Hover);
    }

    internal void ApplyFields(IResourceDictionary resources)
    {
        var field = new SolidColorBrush(Field);
        var focus = new SolidColorBrush(Focus);
        var text = new SolidColorBrush(Text);
        var placeholder = new SolidColorBrush(Secondary);
        resources["TextControlBackground"] = resources["TextControlBackgroundFocused"] = field;
        resources["TextControlBackgroundPointerOver"] = new SolidColorBrush(Hover);
        resources["TextControlBorderBrush"] = Brush.Parse(theme.Border);
        resources["TextControlBorderBrushPointerOver"] = placeholder;
        resources["TextControlBorderBrushFocused"] = focus;
        foreach (var suffix in new[] { "", "PointerOver", "Focused" })
        {
            resources["TextControlForeground" + suffix] = text;
            resources["TextControlPlaceholderForeground" + suffix] = placeholder;
        }
    }

    internal static Color FieldFor(Color surface) => Blend(surface, Colors.White, 1d / 12);

    private Color Readable(Color candidate, double minimum, Color first, Color second)
    {
        for (int step = 0; step < 20; step++)
        {
            var color = Blend(candidate, Text, step / 20d);
            if (Contrast(color, first) >= minimum && Contrast(color, second) >= minimum)
                return color;
        }
        return Text;
    }

    internal static Color Blend(Color from, Color to, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    internal static double Contrast(Color a, Color b)
    {
        static double Linear(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        static double Luminance(Color color) => 0.2126 * Linear(color.R / 255d)
            + 0.7152 * Linear(color.G / 255d) + 0.0722 * Linear(color.B / 255d);
        var left = Luminance(a);
        var right = Luminance(b);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }
}
