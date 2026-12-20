using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>
/// Wraps a <see cref="ScrollViewer"/> or a scrolling templated control (for example a ListBox) and shows a shadow
/// on each edge that still has hidden content. It never takes input and does not change the wrapped control.
/// </summary>
internal sealed class ScrollEdgeShadows : Grid
{
    private const double EdgeHeight = 10;
    private readonly Control scrollable;
    private readonly Border top = Edge("ScrollShadowTop", VerticalAlignment.Top);
    private readonly Border bottom = Edge("ScrollShadowBottom", VerticalAlignment.Bottom);
    private ScrollViewer? viewer;
    private Color shadow = Color.FromArgb(0x55, 0, 0, 0);
    private IBrush? line;
    private bool reducedEffects;
    private bool ownAppearance;

    internal ScrollEdgeShadows(Control scrollable)
    {
        this.scrollable = scrollable;
        Children.Add(scrollable);
        Children.Add(top);
        Children.Add(bottom);
        Paint();
        scrollable.AttachedToVisualTree += (_, _) =>
        {
            // Views that never receive an appearance follow the main window's one (reduced effects included).
            if (!ownAppearance && PopupChrome.Current is { } current) Apply(current);
            Attach();
        };
        if (scrollable is TemplatedControl templated)
            templated.TemplateApplied += (_, e) => Attach(e.NameScope.Find<ScrollViewer>("PART_ScrollViewer"));
    }

    internal Control Scrollable => scrollable;
    internal bool TopVisible => top.IsVisible;
    internal bool BottomVisible => bottom.IsVisible;

    internal void SetAppearance(ResolvedAppearance appearance)
    {
        ownAppearance = true;
        Apply(appearance);
    }

    private void Apply(ResolvedAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var color = Color.Parse(appearance.Roles.OverlayShadow);
        shadow = Color.FromArgb(0x55, color.R, color.G, color.B);
        line = Brush.Parse(appearance.Roles.OverlayBorder);
        reducedEffects = appearance.ReducedEffects;
        Paint();
    }

    internal void Refresh()
    {
        if (viewer is null) Attach();
        var offset = viewer?.Offset.Y ?? 0;
        var extent = viewer?.Extent.Height ?? 0;
        var port = viewer?.Viewport.Height ?? 0;
        top.IsVisible = viewer is not null && extent > port + 1 && offset > 0.5;
        bottom.IsVisible = viewer is not null && extent > port + 1 && offset + port < extent - 1;
    }

    private void Attach(ScrollViewer? found = null)
    {
        found ??= scrollable as ScrollViewer ?? scrollable.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (found is null || ReferenceEquals(found, viewer)) return;
        if (viewer is not null) viewer.ScrollChanged -= OnScrollChanged;
        viewer = found;
        viewer.ScrollChanged += OnScrollChanged;
        Refresh();
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => Refresh();

    private void Paint()
    {
        top.Background = reducedEffects ? null : Gradient(shadow, fadeDown: true);
        bottom.Background = reducedEffects ? null : Gradient(shadow, fadeDown: false);
        top.Height = bottom.Height = reducedEffects ? 1 : EdgeHeight;
        if (reducedEffects) top.Background = bottom.Background = line;
    }

    private static LinearGradientBrush Gradient(Color color, bool fadeDown) => new()
    {
        StartPoint = new RelativePoint(0, fadeDown ? 0 : 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, fadeDown ? 1 : 0, RelativeUnit.Relative),
        GradientStops = [new GradientStop(color, 0), new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1)]
    };

    private static Border Edge(string name, VerticalAlignment alignment) => new()
    {
        Name = name, Height = EdgeHeight, VerticalAlignment = alignment,
        HorizontalAlignment = HorizontalAlignment.Stretch, IsHitTestVisible = false, IsVisible = false
    };
}
