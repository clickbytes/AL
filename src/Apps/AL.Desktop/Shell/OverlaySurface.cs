using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal class OverlaySurface : Border
{
    private readonly Border shadow = new() { IsHitTestVisible = false };

    internal OverlaySurface() => VisualChildren.Insert(0, shadow);

    internal void SetElevation(ResolvedAppearance appearance, bool upward = false)
    {
        var color = Color.Parse(appearance.Roles.OverlayShadow);
        var tint = Color.FromArgb(0x35, color.R, color.G, color.B);
        shadow.BoxShadow = appearance.ReducedEffects ? default :
            BoxShadows.Parse($"0 {(upward ? -4 : 4)} 16 0 {tint}");
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Isolate the shadow so the content and its hit targets scale together at fractional DPI.
        shadow.Measure(finalSize);
        shadow.Arrange(new Rect(finalSize));
        return base.ArrangeOverride(finalSize);
    }
}
