using System.Diagnostics;
using System.Globalization;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum ResourceHistoryMetric { Cpu, Memory, Both }

// Summary of one metric over a selectable window, drawn as a sampled chart with a two-line text summary.
internal sealed class ResourceHistoryView : StackPanel
{
    private readonly SegmentedChoice metric;
    private readonly SegmentedChoice range;
    private readonly TextBlock summary;
    private readonly HistoryChart chart;
    private IReadOnlyList<TerminalResourceSample> samples = [];
    private long now;

    internal ResourceHistoryView(IBrush text, IBrush muted, IBrush accent)
    {
        Spacing = 4;
        metric = new SegmentedChoice("Resource history metric",
            [("CPU", "CPU use of the host job"), ("Mem", "Memory commit"), ("Both", "CPU and memory")], accent, muted);
        range = new SegmentedChoice("Resource history time range",
            [("1m", "Last 1 minute"), ("5m", "Last 5 minutes")], accent, muted);
        summary = WorkspaceStyle.Label("", text);
        summary.Name = "ResourceHistorySummary";
        chart = new HistoryChart(accent, muted) { Height = 72 };
        Children.Add(metric);
        Children.Add(range);
        Children.Add(chart);
        Children.Add(summary);
        metric.Changed += Refresh;
        range.Changed += Refresh;
        Update([]);
    }

    internal ResourceHistoryMetric Metric
    {
        get => (ResourceHistoryMetric)Math.Max(metric.SelectedIndex, 0);
        set => metric.SelectedIndex = (int)value;
    }

    internal int RangeIndex { get => range.SelectedIndex; set => range.SelectedIndex = value; }

    internal void SetCompact()
    {
        metric.IsVisible = range.IsVisible = false;
        chart.Compact = true;
        chart.Height = 54;
    }

    internal void Update(IReadOnlyList<TerminalResourceSample> history)
        => Update(history, Stopwatch.GetTimestamp());

    internal void Update(IReadOnlyList<TerminalResourceSample> history, long timestamp)
    {
        samples = history;
        now = timestamp;
        Refresh();
    }

    private void Refresh()
    {
        bool both = Metric == ResourceHistoryMetric.Both;
        bool cpu = Metric != ResourceHistoryMetric.Memory;
        int minutes = RangeIndex == 1 ? 5 : 1;
        long start = now - minutes * 60L * Stopwatch.Frequency;
        var points = samples.Where(sample => sample.Timestamp >= start).ToArray();
        double? Value(TerminalResourceSample sample) => cpu ? sample.CpuBasisPoints : sample.CurrentCommitBytes;
        var values = points.Select(Value).OfType<double>().ToArray();
        string Format(double value) => cpu ? ResourceFormatting.Percent((int)Math.Round(value))
            : ResourceFormatting.Memory(ResourceReading<ulong>.Known((ulong)value));
        var last = points.Length > 0 && ResourceFreshness.IsCurrent(points[^1].Timestamp, now)
            ? Value(points[^1]) : null;
        var cap = points.Select(sample => sample.AppliedCpuBasisPoints).Max();
        double scale = cpu ? Math.Max(1000, Math.Max(values.DefaultIfEmpty().Max(), cap ?? 0)) : values.DefaultIfEmpty(1).Max();

        var lines = new List<string>();
        if (values.Length == 0) lines.Add($"No samples in the last {minutes} min.");
        else
        {
            string latest = last is double current ? Format(current) : "unavailable";
            lines.Add($"Now {latest} · {(cpu ? "Avg" : "Min")} {Format(cpu ? values.Average() : values.Min())} · Peak {Format(values.Max())}");
            lines.Add($"Last {minutes} min · {values.Length} samples · Scale 0–{Format(scale)}");
        }
        if (cpu && cap.HasValue) lines.Add("Dashed line: applied CPU limit");
        ulong? latestMemory = points.Length > 0 &&
            ResourceFreshness.IsCurrent(points[^1].Timestamp, now)
            ? points[^1].CurrentCommitBytes : null;
        string memoryReading = latestMemory is ulong bytes
            ? ResourceFormatting.Memory(ResourceReading<ulong>.Known(bytes)) : "Unavailable";
        string reading = last is double observed ? Format(observed) : "Unavailable";
        if (both) lines.Add($"CPU (left) · Memory (right): {memoryReading}");
        summary.Text = chart.Compact
            ? both ? $"CPU {reading} · Memory {memoryReading}" : $"{(cpu ? "CPU" : "Memory")} {reading}"
            : string.Join('\n', lines);

        chart.Set(points.Select(sample => (sample.Timestamp, Value(sample),
            cpu ? (double?)sample.AppliedCpuBasisPoints : null)).ToArray(), start, now, Math.Max(1, scale),
            values.Length > 0 || both ? Format(scale) : null, both ? points : null);
    }

    // Flat two-option selector: an active option is accent-coloured and underlined, an inactive one is muted.
    private sealed class SegmentedChoice : StackPanel
    {
        private readonly ToggleButton[] options;
        private readonly IBrush accent;
        private readonly IBrush muted;
        private int selected = -1;

        internal SegmentedChoice(string automationName, (string Label, string Tip)[] items, IBrush accent, IBrush muted)
        {
            this.accent = accent;
            this.muted = muted;
            Orientation = Orientation.Horizontal;
            Spacing = 2;
            AutomationProperties.SetName(this, automationName);
            options = new ToggleButton[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                int index = i;
                var option = new ToggleButton
                {
                    Content = items[i].Label, Height = 20, MinWidth = 34, Padding = new Thickness(6, 0),
                    CornerRadius = new CornerRadius(0), FontSize = 11, BorderThickness = new Thickness(0, 0, 0, 1),
                    Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                ToolTip.SetTip(option, items[i].Tip);
                option.IsCheckedChanged += (_, _) =>
                {
                    if (option.IsChecked == true) Select(index);
                    else if (selected == index) option.IsChecked = true; // the active option cannot be cleared
                };
                options[i] = option;
                Children.Add(option);
            }
            Select(0);
        }

        internal event Action? Changed;

        internal int SelectedIndex
        {
            get => selected;
            set { if (value >= 0 && value < options.Length) options[value].IsChecked = true; }
        }

        private void Select(int index)
        {
            if (index == selected) return;
            selected = index;
            for (int i = 0; i < options.Length; i++)
            {
                bool active = i == index;
                options[i].IsChecked = active;
                options[i].Foreground = active ? accent : muted;
                options[i].BorderBrush = active ? accent : Brushes.Transparent;
                options[i].FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
            }
            Changed?.Invoke();
        }
    }

    private sealed class HistoryChart(IBrush accent, IBrush muted) : Control
    {
        private const double GutterWidth = 52;
        private const double Inset = 4;
        private readonly Pen usagePen = new(accent, 1.5);
        private readonly Pen limitPen = new(muted, 1, DashStyle.Dash);
        private readonly Pen axisPen = new(muted, 1);
        private readonly Pen memoryPen = new(accent, 1.5, DashStyle.Dot);
        private readonly IBrush fill = Tint(accent);
        private (long Time, double? Value, double? Limit)[] points = [];
        private long start;
        private long end;
        private double maximum;
        private string? topLabel;
        private IReadOnlyList<TerminalResourceSample>? overlay;
        private double memoryMaximum;
        internal bool Compact { get; set; }
        private double LeftInset => Compact ? Inset : GutterWidth;
        private Rect Plot => new(LeftInset, Inset, Math.Max(0, Bounds.Width - LeftInset -
            (Compact || overlay is null ? Inset : GutterWidth)), Math.Max(0, Bounds.Height - 2 * Inset));

        internal void Set((long Time, double? Value, double? Limit)[] values, long from, long to, double ceiling,
            string? scaleLabel, IReadOnlyList<TerminalResourceSample>? memory = null)
        {
            points = values;
            start = from;
            end = to;
            topLabel = scaleLabel;
            overlay = memory;
            memoryMaximum = memory is null ? 1 : Math.Max(1d, memory.Max(sample => sample.CurrentCommitBytes) ?? 0);
            if (memory is null) ToolTip.SetTip(this, null);
            maximum = values.Aggregate(ceiling, (scale, value) =>
                Math.Max(scale, Math.Max(value.Value ?? 0, value.Limit ?? 0)));
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (end <= start) return;
            var plot = Plot;
            if (overlay is not null && !Compact) context.FillRectangle(Brushes.Transparent, plot);
            if (!Compact) DrawAxes(context, plot);
            if (points.All(point => point.Value is null) &&
                (overlay is null || overlay.All(sample => sample.CurrentCommitBytes is null)))
            {
                if (!Compact) DrawEmpty(context, plot);
                return;
            }
            DrawUsage(context, plot);
            DrawLimit(context, plot);
            if (overlay is not null) DrawMemory(context, plot);
        }

        private void DrawMemory(DrawingContext context, Rect plot)
        {
            long? previous = null;
            Point last = default;
            foreach (var sample in overlay!)
            {
                if (sample.CurrentCommitBytes is not ulong bytes)
                {
                    previous = null;
                    continue;
                }
                var point = Position(plot, sample.Timestamp, bytes / memoryMaximum * maximum);
                if (previous is long time && Stopwatch.GetElapsedTime(time, sample.Timestamp) <= TimeSpan.FromSeconds(3))
                    context.DrawLine(memoryPen, last, point);
                context.DrawLine(memoryPen, point, point + new Vector(1, 0));
                previous = sample.Timestamp;
                last = point;
            }
            if (Compact) return;
            var top = Label(FormatMemory((ulong)memoryMaximum));
            var zero = Label("0");
            context.DrawLine(axisPen, plot.TopRight, plot.BottomRight);
            context.DrawText(top, plot.TopRight + new Vector(4, 0));
            context.DrawText(zero, plot.BottomRight + new Vector(4, -zero.Height));
        }

        private static string FormatMemory(ulong? bytes) => bytes is ulong value
            ? ResourceFormatting.Memory(ResourceReading<ulong>.Known(value)) : "Unavailable";

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var plot = Plot;
            var pointer = e.GetPosition(this);
            if (overlay is not { Count: > 0 } samples || plot.Width <= 0 || !plot.Contains(pointer))
            {
                ToolTip.SetTip(this, null);
                return;
            }
            var time = start + (long)((pointer.X - plot.Left) / plot.Width * (end - start));
            var sample = samples.MinBy(sample => Math.Abs(sample.Timestamp - time));
            var cpu = sample.CpuBasisPoints is int usage ? ResourceFormatting.Percent(usage) : "Unavailable";
            var age = Stopwatch.GetElapsedTime(sample.Timestamp, end);
            ToolTip.SetTip(this, $"{Math.Max(0, age.TotalSeconds):0.#} s ago · CPU {cpu} · Memory {FormatMemory(sample.CurrentCommitBytes)}");
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            ToolTip.SetTip(this, null);
        }

        // Translucent accent under the usage line; non-solid brushes are used as given.
        private static IBrush Tint(IBrush brush) => brush is ISolidColorBrush solid
            ? new SolidColorBrush(Color.FromArgb(0x30, solid.Color.R, solid.Color.G, solid.Color.B))
            : brush;

        private FormattedText Label(string text) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, muted);

        private Point Position(Rect plot, long time, double value) => new(
            plot.Left + plot.Width * (time - start) / (end - start),
            plot.Bottom - plot.Height * value / maximum);

        private void DrawAxes(DrawingContext context, Rect plot)
        {
            context.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
            context.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
            var zero = Label("0");
            context.DrawText(zero, new Point(plot.Left - 4 - zero.Width, plot.Bottom - zero.Height));
            if (topLabel is null) return;
            var top = Label(topLabel);
            context.DrawText(top, new Point(plot.Left - 4 - top.Width, plot.Top));
        }

        private void DrawEmpty(DrawingContext context, Rect plot)
        {
            var message = Label("No samples in this window");
            context.DrawText(message, new Point(plot.Left + (plot.Width - message.Width) / 2,
                plot.Top + (plot.Height - message.Height) / 2));
        }

        // Splits usage into runs: a missing value or a gap longer than 3 s starts a new run.
        private List<List<Point>> UsageRuns(Rect plot)
        {
            var runs = new List<List<Point>>();
            long previous = 0;
            bool continues = false;
            foreach (var point in points)
            {
                if (point.Value is not double sample)
                {
                    continues = false;
                    continue;
                }
                bool joins = continues && Stopwatch.GetElapsedTime(previous, point.Time) <= TimeSpan.FromSeconds(3);
                if (!joins) runs.Add([]);
                runs[^1].Add(Position(plot, point.Time, sample));
                previous = point.Time;
                continues = true;
            }
            return runs;
        }

        private void DrawUsage(DrawingContext context, Rect plot)
        {
            var area = new StreamGeometry();
            var line = new StreamGeometry();
            using (var areaContext = area.Open())
            using (var lineContext = line.Open())
            {
                foreach (var run in UsageRuns(plot))
                {
                    areaContext.BeginFigure(new Point(run[0].X, plot.Bottom), true);
                    foreach (var point in run) areaContext.LineTo(point);
                    areaContext.LineTo(new Point(run[^1].X, plot.Bottom));
                    areaContext.EndFigure(true);
                    lineContext.BeginFigure(run[0], false);
                    foreach (var point in run.Skip(1)) lineContext.LineTo(point);
                    lineContext.EndFigure(false);
                }
            }
            if (overlay is null && !Compact) context.DrawGeometry(fill, null, area);
            context.DrawGeometry(null, usagePen, line);
            foreach (var point in points)
            {
                if (point.Value is not double sample) continue;
                var dot = Position(plot, point.Time, sample);
                context.DrawLine(usagePen, dot, dot + new Vector(1, 0));
            }
        }

        private void DrawLimit(DrawingContext context, Rect plot)
        {
            for (int i = 1; i < points.Length; i++)
            {
                var previous = points[i - 1];
                var point = points[i];
                if (Stopwatch.GetElapsedTime(previous.Time, point.Time) > TimeSpan.FromSeconds(3)) continue;
                if (previous.Limit is double oldCap && point.Limit is double cap)
                {
                    context.DrawLine(limitPen, Position(plot, previous.Time, oldCap), Position(plot, point.Time, oldCap));
                    context.DrawLine(limitPen, Position(plot, point.Time, oldCap), Position(plot, point.Time, cap));
                }
            }
        }
    }
}
