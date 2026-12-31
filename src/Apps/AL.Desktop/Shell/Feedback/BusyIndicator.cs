using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

// One indicator per independent surface. A newer read supersedes the older one,
// even when their continuations return out of order.
internal sealed class BusyIndicator : Grid
{
    private readonly Control? idle;
    private readonly TextBlock label;
    private readonly TextBlock detail;
    private readonly DockPanel pending;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private Operation? current;

    internal BusyIndicator(IBrush ink, Control? idle = null)
    {
        this.idle = idle;
        if (idle is not null) Children.Add(idle);
        label = Line(ink);
        detail = Line(ink);
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        DockPanel.SetDock(detail, Dock.Right);
        pending = new DockPanel
        {
            IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = idle is null ? new Thickness(4, 0) : default,
            Children = { detail, label }
        };
        Children.Add(pending);
        timer.Tick += (_, _) => RenderProgress();
        AttachedToVisualTree += (_, _) => Schedule();
        DetachedFromVisualTree += (_, _) => HideProgress();
        PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (IsVisible) Schedule();
            else HideProgress();
        };
    }

    private static TextBlock Line(IBrush ink) => new()
    {
        Foreground = ink, FontSize = WorkspaceStyle.FontSize, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    internal Operation Begin(string message, int total = 0)
    {
        var next = new Operation(this, message, total);
        current = next;
        Schedule();
        return next;
    }

    private void Schedule()
    {
        if (current is null || !IsVisible || !this.IsAttachedToVisualTree()) return;
        current.Clock.Start();
        if (pending.IsVisible) RenderProgress();
        timer.Stop();
        timer.Start();
    }

    internal void Clear()
    {
        current = null;
        HideProgress();
    }

    private void HideProgress()
    {
        timer.Stop();
        current?.Clock.Stop();
        pending.IsVisible = false;
        label.Text = detail.Text = null;
        if (idle is not null) idle.Opacity = 1;
    }

    private void RenderProgress()
    {
        if (current is not { } job) return;
        var seconds = (int)job.Clock.Elapsed.TotalSeconds;
        var caption = job.Message;
        if (label.Text != caption)
        {
            label.Text = caption;
            AutomationProperties.SetName(label, caption);
        }
        var count = job.Total > 1 ? $"  {job.Processed} / {job.Total}" : "";
        var text = seconds < 1 ? count : $"{count}  {seconds} s";
        if (detail.Text != text) detail.Text = text;
        if (pending.IsVisible) return;
        if (idle is not null) idle.Opacity = 0;
        pending.IsVisible = true;
    }

    internal sealed class Operation(BusyIndicator parent, string message, int total) : IDisposable
    {
        private int processed;
        internal Stopwatch Clock { get; } = new();
        internal string Message { get; set; } = message;
        internal int Total => total;
        internal int Processed => Volatile.Read(ref processed);

        // A worker can report every file without queuing a UI callback for each one.
        internal void Report(int count) => Volatile.Write(ref processed, count);

        public void Dispose()
        {
            if (parent.current == this) parent.Clear();
        }
    }
}
