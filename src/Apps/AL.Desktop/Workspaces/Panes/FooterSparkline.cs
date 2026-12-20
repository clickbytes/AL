using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class FooterSparkline : Control
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(2.5);
    private readonly bool isCpu;
    private Pen pen = new(Brushes.Transparent);
    private IReadOnlyList<TerminalResourceSample> samples = [];

    internal FooterSparkline(bool isCpu)
    {
        this.isCpu = isCpu;
        Width = 36;
        Height = 10;
        IsHitTestVisible = false;
    }

    internal void Update(IReadOnlyList<TerminalResourceSample> values)
    {
        samples = values;
        InvalidateVisual();
    }

    internal void SetColor(IBrush brush)
    {
        pen = new(brush);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (samples.Count == 0) return;

        var end = samples[^1].Timestamp;
        double max = isCpu ? 10_000 : 1;
        if (!isCpu)
            foreach (var sample in samples)
                if (Stopwatch.GetElapsedTime(sample.Timestamp, end) <= Interval && sample.CurrentCommitBytes is ulong memory)
                    max = Math.Max(max, memory);
        Point? prior = null;
        long priorTime = 0;
        foreach (var sample in samples)
        {
            var age = Stopwatch.GetElapsedTime(sample.Timestamp, end);
            if (age > Interval) continue;
            double? value = isCpu ? sample.CpuBasisPoints : sample.CurrentCommitBytes;
            if (value is not double observed)
            {
                prior = null;
                continue;
            }

            var point = new Point(Bounds.Width * (1 - age / Interval),
                0.5 + (Bounds.Height - 1) * (1 - Math.Clamp(observed / max, 0, 1)));
            if (prior is Point start && Stopwatch.GetElapsedTime(priorTime, sample.Timestamp) <= MaxGap)
                context.DrawLine(pen, start, point);
            prior = point;
            priorTime = sample.Timestamp;
        }
    }
}
