using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class FooterSparkline : Control
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(2.5);
    private const double FillOpacity = 0x28 / 255d;
    private const double BaselineOpacity = 0x30 / 255d;
    // A shorter line, about ten seconds of history, reads as a stray dot or bar.
    private const double MinRunWidth = 6;
    private readonly bool isCpu;
    private Pen pen = new(Brushes.Transparent);
    private IBrush fill = Brushes.Transparent;
    private Pen baseline = new(Brushes.Transparent);
    private Color? tintColor;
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
        var color = (brush as ISolidColorBrush)?.Color;
        if (color is not null && color == tintColor && ReferenceEquals(pen.Brush, brush))
            return;

        tintColor = color;
        pen = new(brush);
        fill = Tint(brush, FillOpacity);
        baseline = new(Tint(brush, BaselineOpacity));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var runs = BuildRuns().Where(run => run[^1].X - run[0].X >= MinRunWidth).ToList();
        if (runs.Count == 0)
        {
            // No drawable data: show a faint baseline so the graph slot is not empty.
            var y = Bounds.Height - 0.5;
            context.DrawLine(baseline, new Point(0, y), new Point(Bounds.Width, y));
            return;
        }

        foreach (var run in runs)
        {
            var area = new StreamGeometry();
            using (var geometry = area.Open())
            {
                geometry.BeginFigure(new Point(run[0].X, Bounds.Height), true);
                foreach (var point in run) geometry.LineTo(point);
                geometry.LineTo(new Point(run[^1].X, Bounds.Height));
                geometry.EndFigure(true);
            }
            context.DrawGeometry(fill, null, area);
        }

        foreach (var run in runs)
            for (var i = 1; i < run.Count; i++)
                context.DrawLine(pen, run[i - 1], run[i]);
    }

    // Splits the last minute of samples into contiguous runs; gaps or missing values start a new run.
    private List<List<Point>> BuildRuns()
    {
        var runs = new List<List<Point>>();
        if (samples.Count == 0) return runs;

        var end = samples[^1].Timestamp;
        double max = isCpu ? 10_000 : 1;
        if (!isCpu)
            foreach (var sample in samples)
                if (Stopwatch.GetElapsedTime(sample.Timestamp, end) <= Interval && sample.CurrentCommitBytes is ulong memory)
                    max = Math.Max(max, memory);

        List<Point>? current = null;
        long priorTime = 0;
        foreach (var sample in samples)
        {
            var age = Stopwatch.GetElapsedTime(sample.Timestamp, end);
            if (age > Interval) continue;
            double? value = isCpu ? sample.CpuBasisPoints : sample.CurrentCommitBytes;
            if (value is not double observed)
            {
                current = null;
                continue;
            }

            var point = new Point(Bounds.Width * (1 - age / Interval),
                0.5 + (Bounds.Height - 1) * (1 - Math.Clamp(observed / max, 0, 1)));
            if (current is null || Stopwatch.GetElapsedTime(priorTime, sample.Timestamp) > MaxGap)
            {
                current = [];
                runs.Add(current);
            }
            current.Add(point);
            priorTime = sample.Timestamp;
        }
        return runs;
    }

    // Fill and baseline reuse the line colour at a fixed alpha; non-solid brushes get no fill.
    private static IBrush Tint(IBrush brush, double opacity) =>
        brush is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, opacity) : Brushes.Transparent;
}
