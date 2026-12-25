using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>
/// Places the second child right after the first. The second is measured first, so it stays in view and the
/// first gets the space that is left. The children stay in their visual order, which the Tab key follows.
/// </summary>
internal sealed class TrailingPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        Control first = Children[0], trailing = Children[1];
        trailing.Measure(availableSize);
        first.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - trailing.DesiredSize.Width)));
        return new Size(first.DesiredSize.Width + trailing.DesiredSize.Width,
            Math.Max(first.DesiredSize.Height, trailing.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Control first = Children[0], trailing = Children[1];
        var width = Math.Min(first.DesiredSize.Width, Math.Max(0, finalSize.Width - trailing.DesiredSize.Width));
        first.Arrange(new Rect(0, 0, width, finalSize.Height));
        trailing.Arrange(new Rect(width, 0, trailing.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
