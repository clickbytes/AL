using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

// A newer read supersedes an older one in a single view. A window also hosts
// independent actions which must survive one another's completion.
internal sealed class BusyIndicator : Grid, IActivity
{
    private readonly Control? idle;
    private readonly TextBlock label;
    private readonly TextBlock detail;
    private readonly TextBlock itemName;
    private readonly DockPanel pending;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly List<Operation> operations = [];
    private readonly bool concurrent;
    private readonly ActivityMark mark;
    private readonly List<Visual> ancestors = [];
    internal string? Summary { get; private set; }
    internal event Action? SummaryChanged;
    private bool summaryChanged;
    private Operation? fallback;
    private bool CanRender => ancestors.Count > 0 && ancestors.All(v =>
        v.IsVisible && v is not Window { WindowState: WindowState.Minimized } &&
        v is not Control { IsEnabled: false, Parent: AlDialogHost });

    internal BusyIndicator(IBrush ink, Control? idle = null, bool concurrent = false)
    {
        this.concurrent = concurrent;
        this.idle = idle;
        if (idle is not null) Children.Add(idle);
        label = Line(ink);
        detail = Line(ink);
        itemName = Line(ink);
        itemName.MaxWidth = 142;
        itemName.Margin = new Thickness(8, 0, 0, 0);
        itemName.IsVisible = false;
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        DockPanel.SetDock(detail, Dock.Right);
        DockPanel.SetDock(itemName, Dock.Right);
        mark = new ActivityMark(ink);
        DockPanel.SetDock(mark, Dock.Left);
        pending = new DockPanel
        {
            IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = idle is null ? new Thickness(4, 0) : default,
            Children = { mark, detail, itemName, label }
        };
        Children.Add(pending);
        timer.Tick += (_, _) => RenderProgress();
        AttachedToVisualTree += (_, _) => WatchVisibility();
        DetachedFromVisualTree += (_, _) => UnwatchVisibility();
    }

    private static TextBlock Line(IBrush ink) => new()
    {
        Foreground = ink, FontSize = WorkspaceStyle.FontSize, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    IDisposable IActivity.Begin(string message) => Begin(message);

    internal Operation Begin(string message, int total = 0, bool animate = true)
    {
        var next = new Operation(this, message, total) { Animate = animate };
        if (fallback is not null)
        {
            operations.Remove(fallback);
            fallback = null;
        }
        if (!concurrent) operations.Clear();
        operations.Add(next);
        summaryChanged = true;
        if (ancestors.Count == 0) WatchVisibility();
        else Schedule();
        return next;
    }

    // A palette command can open an editor or hand off to a more specific job.
    // Don't report both as independent work.
    internal Operation? BeginFallback(string message) =>
        operations.Count != 0 ? null : fallback = Begin(message);

    private void WatchVisibility()
    {
        if (operations.Count == 0 || !this.IsAttachedToVisualTree() || ancestors.Count != 0) return;
        for (Visual? v = this; v is not null; v = v.GetVisualParent())
        {
            ancestors.Add(v);
            v.PropertyChanged += VisibilityChanged;
        }
        Schedule();
    }

    private void UnwatchVisibility()
    {
        foreach (var visual in ancestors) visual.PropertyChanged -= VisibilityChanged;
        ancestors.Clear();
        HideProgress();
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty ||
            e.Property == IsEnabledProperty && sender is Control { Parent: AlDialogHost }) Schedule();
    }

    private void Schedule()
    {
        if (!CanRender) { HideProgress(); return; }
        foreach (var job in operations) job.Clock.Start();
        if (pending.IsVisible && !concurrent) RenderProgress();
        if (!concurrent) timer.Stop();
        timer.Start();
    }

    internal void Clear()
    {
        operations.Clear();
        fallback = null;
        UnwatchVisibility();
    }

    private void End(Operation completed)
    {
        if (!operations.Remove(completed)) return;
        if (fallback == completed) fallback = null;
        summaryChanged = true;
        if (operations.Count == 0) Clear();
        else if (pending.IsVisible) RenderProgress();
    }

    private void HideProgress()
    {
        timer.Stop();
        foreach (var job in operations) job.Clock.Stop();
        pending.IsVisible = false;
        ShowSummary(null);
        summaryChanged = true;
        itemName.IsVisible = false;
        label.Text = detail.Text = itemName.Text = null;
        if (idle is not null) idle.Opacity = 1;
    }

    private void ShowSummary(string? value)
    {
        if (value == Summary) return;
        Summary = value;
        ToolTip.SetTip(this, value);
        AutomationProperties.SetHelpText(this, value ?? "");
        SummaryChanged?.Invoke();
    }

    private void RenderProgress()
    {
        if (operations.Count == 0) return;
        var job = operations[^1];
        var seconds = (int)job.Clock.Elapsed.TotalSeconds;
        var item = job.Item;
        var caption = job.Message;
        if (label.Text != caption)
        {
            label.Text = caption;
            AutomationProperties.SetName(label, caption);
        }
        if (summaryChanged)
        {
            ShowSummary(string.Join(Environment.NewLine, operations.Select(x => x.Message)));
            summaryChanged = false;
        }
        var reduced = TopLevel.GetTopLevel(this) is IEffectsWindow window
            ? window.ReducedActivityEffects : PopupChrome.Current?.ReducedEffects == true;
        mark.Update(job.Processed, job.Total, reduced || !job.Animate);
        var units = item is null ? "" : " checked";
        var count = job.Total > 1 ? $"  {job.Processed} / {job.Total}{units}" : "";
        if (operations.Count > 1) count += $"  +{operations.Count - 1}";
        var text = seconds < 1 ? count : $"{count}  {seconds} s";
        if (detail.Text != text) detail.Text = text;
        itemName.IsVisible = item is not null && MaxWidth >= 360;
        if (itemName.Text != item) itemName.Text = item;
        if (pending.IsVisible) return;
        if (idle is not null) idle.Opacity = 0;
        pending.IsVisible = true;
    }

    internal sealed class Operation(BusyIndicator parent, string message, int total) : IDisposable
    {
        private int processed;
        private string? item;
        internal string? Item => Volatile.Read(ref item);
        internal void ShowItem(string value) => Volatile.Write(ref item, value);
        internal Stopwatch Clock { get; } = new();
        internal bool Animate { get; init; }
        internal string Message
        {
            get => message;
            set { message = value; parent.summaryChanged = true; }
        }
        internal int Total => total;
        internal int Processed => Volatile.Read(ref processed);

        // A worker can report every file without queuing a UI callback for each one.
        internal void Report(int count) => Volatile.Write(ref processed, count);

        public void Dispose() => parent.End(this);
    }
}
