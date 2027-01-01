using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace AL.Desktop;

internal static class DockAssistantViewport
{
    // A short split must scroll without measuring the sources list at infinite height.
    internal static ScrollViewer Create(Control page, out Border host)
    {
        const double minimum = 480;
        var content = new Border { Child = page, Height = minimum };
        host = content;
        var viewport = new ScrollViewer
        {
            Name = "DockAssistantViewport", Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        viewport.SizeChanged += (_, e) => content.Height = Math.Max(minimum, e.NewSize.Height);
        return viewport;
    }
}
