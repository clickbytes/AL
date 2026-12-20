using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

// Small corner overlay with UI frame times. It never takes input, and Stop() leaves no timer or callback behind.
internal sealed class ChaosHud : Border
{
    private readonly ChaosFrameStats stats = new();
    private readonly TextBlock text = new()
    {
        FontFamily = new FontFamily("Consolas, Cascadia Mono, monospace"), FontSize = 11, Foreground = Brushes.White
    };
    private readonly DispatcherTimer heartbeat = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private TopLevel? host;
    private TimeSpan? lastFrame;
    private bool running;

    internal ChaosHud()
    {
        IsHitTestVisible = false;
        Focusable = false;
        CornerRadius = new CornerRadius(0);
        Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0));
        Padding = new Thickness(6, 3);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 36, 8, 0);
        Child = text;
        heartbeat.Tick += (_, _) => text.Text = stats.Snapshot(Now).Format();
    }

    internal void Start(TopLevel top)
    {
        if (running) return;
        running = true;
        host = top;
        lastFrame = null;
        stats.Clear();
        text.Text = ChaosFrameSnapshot.Empty.Format();
        heartbeat.Start();
        top.RequestAnimationFrame(OnFrame);
    }

    internal void Stop()
    {
        running = false;
        heartbeat.Stop();
        host = null;
        stats.Clear();
    }

    // Measured on the UI thread's own clock: a stalled thread delays the callback, which is what a hitch is.
    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    private void OnFrame(TimeSpan _)
    {
        if (!running) return;
        var now = Now;
        if (lastFrame is { } previous) stats.AddFrame(now, (now - previous).TotalMilliseconds);
        lastFrame = now;
        host?.RequestAnimationFrame(OnFrame);
    }
}
