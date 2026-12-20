using System.Diagnostics;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum ResourceHistoryMetric { Cpu, Memory }

internal sealed class ResourceHistoryView : StackPanel
{
    private readonly ComboBox metric;
    private readonly ComboBox range;
    private readonly TextBlock summary;
    private readonly HistoryChart chart;
    private IReadOnlyList<TerminalResourceSample> samples = [];
    private long now;

    internal ResourceHistoryView(IBrush text, IBrush muted, IBrush accent)
    {
        Spacing = 4;
        metric = new ComboBox { ItemsSource = new[] { "CPU", "Memory commit" }, SelectedIndex = 0 };
        range = new ComboBox { ItemsSource = new[] { "1 min", "5 min" }, SelectedIndex = 0 };
        AutomationProperties.SetName(metric, "Resource history metric");
        AutomationProperties.SetName(range, "Resource history time range");
        summary = ResourceDisplay.Label("", text);
        chart = new HistoryChart(accent, muted) { Height = 62 };
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { metric, range } });
        Children.Add(chart);
        Children.Add(summary);
        metric.SelectionChanged += (_, _) => Refresh();
        range.SelectionChanged += (_, _) => Refresh();
        Update([]);
    }

    internal ResourceHistoryMetric Metric
    {
        get => (ResourceHistoryMetric)Math.Max(metric.SelectedIndex, 0);
        set => metric.SelectedIndex = (int)value;
    }

    internal int RangeIndex { get => range.SelectedIndex; set => range.SelectedIndex = value; }

    internal void Update(IReadOnlyList<TerminalResourceSample> history)
    {
        samples = history;
        now = Stopwatch.GetTimestamp();
        Refresh();
    }

    private void Refresh()
    {
        bool cpu = Metric == ResourceHistoryMetric.Cpu;
        int minutes = RangeIndex == 1 ? 5 : 1;
        long start = now - minutes * 60L * Stopwatch.Frequency;
        var points = samples.Where(sample => sample.Timestamp >= start).ToArray();
        double? Value(TerminalResourceSample sample) => cpu ? sample.CpuBasisPoints : sample.CurrentCommitBytes;
        var values = points.Select(Value).OfType<double>().ToArray();
        string Format(double value) => cpu ? ResourceFormatting.Percent((int)Math.Round(value))
            : ResourceFormatting.Memory(ResourceReading<ulong>.Known((ulong)value));
        var last = points.Length > 0 && Stopwatch.GetElapsedTime(points[^1].Timestamp, now) <= TimeSpan.FromSeconds(3)
            ? Value(points[^1]) : null;
        summary.Text = values.Length == 0 ? $"No samples in the last {minutes} min."
            : $"Now { (last is double current ? Format(current) : "unavailable") }\n{(cpu ? "Average" : "Minimum")} {Format(cpu ? values.Average() : values.Min())} · Peak {Format(values.Max())}\nLast {minutes} min · {values.Length} samples";
        var cap = points.Select(sample => sample.AppliedCpuBasisPoints).Max();
        double scale = cpu ? Math.Max(1000, Math.Max(values.DefaultIfEmpty().Max(), cap ?? 0)) : values.DefaultIfEmpty(1).Max();
        if (values.Length > 0) summary.Text += $"\nScale 0–{Format(scale)}";
        if (cpu && cap.HasValue)
            summary.Text += "\nDashed line: applied CPU limit";
        chart.Set(points.Select(sample => (sample.Timestamp, Value(sample),
            cpu ? (double?)sample.AppliedCpuBasisPoints : null)).ToArray(), start, now, Math.Max(1, scale));
    }

    private sealed class HistoryChart(IBrush accent, IBrush muted) : Control
    {
        private (long Time, double? Value, double? Limit)[] points = [];
        private long start;
        private long end;
        private double maximum;

        internal void Set((long Time, double? Value, double? Limit)[] values, long from, long to, double ceiling)
        {
            points = values;
            start = from;
            end = to;
            maximum = values.Aggregate(ceiling, (scale, value) =>
                Math.Max(scale, Math.Max(value.Value ?? 0, value.Limit ?? 0)));
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (end <= start) return;
            Point Position(long time, double value) => new(
                Bounds.Width * (time - start) / (end - start),
                Bounds.Height - 1 - (Bounds.Height - 2) * value / maximum);
            var usage = new Pen(accent, 1.5);
            var limit = new Pen(muted, 1, DashStyle.Dash);
            for (int i = 0; i < points.Length; i++)
            {
                var point = points[i];
                if (point.Value is double sample)
                {
                    var position = Position(point.Time, sample);
                    context.DrawLine(usage, position, position + new Vector(1, 0));
                }
                if (i == 0 || Stopwatch.GetElapsedTime(points[i - 1].Time, point.Time) > TimeSpan.FromSeconds(3)) continue;
                var previous = points[i - 1];
                if (previous.Value is double first && point.Value is double second)
                    context.DrawLine(usage, Position(previous.Time, first), Position(point.Time, second));
                if (previous.Limit is double oldCap && point.Limit is double cap)
                {
                    context.DrawLine(limit, Position(previous.Time, oldCap), Position(point.Time, oldCap));
                    context.DrawLine(limit, Position(point.Time, oldCap), Position(point.Time, cap));
                }
            }
        }
    }
}
