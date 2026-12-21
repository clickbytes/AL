using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class PinnedResourceHistory
{
    internal static ResourceHistoryView? Toggle(Grid area, ResourceHistoryView? current,
        ResourceHistoryMetric metric, int rangeIndex, IBrush text, IBrush muted, IBrush accent)
    {
        if (current is not null)
        {
            area.Children.Remove(current);
            return null;
        }

        var view = new ResourceHistoryView(text, muted, accent)
        {
            Name = "PinnedResourceHistory",
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(8, 0, 8, 4),
            Opacity = 0.65
        };
        view.SetCompact();
        view.Metric = metric;
        view.RangeIndex = rangeIndex;
        area.Children.Add(view);
        return view;
    }
}
