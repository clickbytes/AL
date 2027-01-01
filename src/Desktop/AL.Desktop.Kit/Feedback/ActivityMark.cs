using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// Draw in the existing line box. Sampling follows BusyIndicator's throttled
// clock, so file reports never start animations or queue individual frames.
internal sealed class ActivityMark : Control
{
    private readonly IBrush ink;
    private int step;
    private double fraction = -1;

    internal ActivityMark(IBrush ink)
    {
        this.ink = ink;
        Width = 19;
        Height = 10;
        Margin = new Thickness(0, 0, 6, 0);
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
    }

    internal void Update(int processed, int total, bool reduced)
    {
        var progress = total > 1 ? Math.Clamp((double)processed / total, 0, 1) : -1;
        var next = reduced || total > 1 ? -1 : (step + 1) % 6;
        if (step == next && fraction == progress) return;
        step = next;
        fraction = progress;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (fraction >= 0)
        {
            using (context.PushOpacity(.30)) context.FillRectangle(ink, new Rect(0, 3, 19, 4));
            if (fraction > 0) context.FillRectangle(ink, new Rect(0, 3, 19 * fraction, 4));
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            var bright = step < 0 || i == 3 - Math.Abs(3 - step);
            using (context.PushOpacity(bright ? 1 : .4))
                context.FillRectangle(ink, new Rect(5 * i, 3, 4, 4));
        }
    }
}
