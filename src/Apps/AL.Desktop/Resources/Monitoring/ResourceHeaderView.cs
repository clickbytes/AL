using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class ResourceHeaderView : StackPanel
{
    internal const double ValuesWidth = 154;
    internal const double ChartsWidth = 236;
    private readonly TextBlock cpu = Reading("HeaderCpu");
    private readonly TextBlock memory = Reading("HeaderMemory");
    private readonly FooterSparkline cpuChart = new(true);
    private readonly FooterSparkline memoryChart = new(false);
    private IReadOnlyList<TerminalResourceSample> history = [];
    private long now;
    private IBrush text = Brushes.White;
    private IBrush muted = Brushes.Gray;
    private IBrush low = Brushes.Green;
    private IBrush elevated = Brushes.Goldenrod;
    private IBrush nearLimit = Brushes.Red;
    private IBrush? cpuChartColor;
    private IBrush? memoryChartColor;
    private bool showReadings;
    private bool showCharts;

    internal ResourceHeaderView()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 5;
        Children.AddRange([cpu, cpuChart, memory, memoryChart]);
    }

    private static TextBlock Reading(string name) => new()
    {
        Name = name,
        FontSize = WorkspaceStyle.FontSize,
        VerticalAlignment = VerticalAlignment.Center
    };

    internal void SetTheme(TerminalTheme theme)
    {
        var colors = new ThemeColors(theme);
        text = new SolidColorBrush(colors.Text);
        muted = Brush.Parse(theme.Muted);
        low = Brush.Parse(theme.IsLight ? "#246244" : "#63C596");
        elevated = new SolidColorBrush(colors.Warning);
        nearLimit = new SolidColorBrush(colors.Danger);
        Refresh();
    }

    internal void SetDisplay(bool readings, bool charts)
    {
        if (showReadings == readings && showCharts == charts) return;
        showReadings = readings;
        showCharts = charts;
        cpuChart.IsVisible = memoryChart.IsVisible = charts;
        Refresh();
    }

    internal void Update(IReadOnlyList<TerminalResourceSample> samples) =>
        Update(samples, System.Diagnostics.Stopwatch.GetTimestamp());

    internal void Update(IReadOnlyList<TerminalResourceSample> samples, long timestamp)
    {
        history = samples;
        now = timestamp;
        Refresh();
    }

    private void Refresh()
    {
        if (!showReadings) return;
        TerminalResourceSample? latest = history.Count > 0 &&
            ResourceFreshness.IsCurrent(history[^1].Timestamp, now) ? history[^1] : null;
        cpu.Text = latest?.CpuBasisPoints is int usage ? $"CPU {ResourceFormatting.Percent(usage)}" : "CPU —";
        memory.Text = latest?.CurrentCommitBytes is ulong bytes
            ? $"RAM {ResourceFormatting.Memory(ResourceReading<ulong>.Known(bytes))}" : "RAM —";
        var color = latest?.CpuBasisPoints is int current && latest?.AppliedCpuBasisPoints is int limit && limit > 0
            ? (current / (double)limit) switch
            {
                >= .9 => nearLimit,
                >= .7 => elevated,
                _ => low
            }
            : muted;
        cpu.Foreground = color;
        memory.Foreground = latest?.CurrentCommitBytes is not null ? text : muted;
        if (!showCharts) return;
        if (cpuChartColor != color)
        {
            cpuChartColor = color;
            cpuChart.SetColor(color);
        }
        if (memoryChartColor != muted)
        {
            memoryChartColor = muted;
            memoryChart.SetColor(muted);
        }
        cpuChart.Update(history);
        memoryChart.Update(history);
    }
}
