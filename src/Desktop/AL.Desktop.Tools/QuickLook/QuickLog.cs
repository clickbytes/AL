using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Follows a path rather than an open handle so log rotation and truncation are visible.</summary>
internal sealed class QuickLog : IDisposable
{
    private readonly string path;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBox query = new() { Name = "QuickLookFilter", Watermark = "Filter lines…  Ctrl+F" };
    private readonly CheckBox follow = new() { Name = "QuickLookFollow", Content = "Follow" };
    private readonly SelectableTextBlock output;
    private readonly ScrollViewer viewer;
    private readonly TextBlock status;
    private QuickText snapshot;
    private bool disposed;
    private bool reading;

    internal QuickLog(string path, QuickText text, TerminalTheme theme, TextBlock status)
    {
        this.path = path;
        this.status = status;
        snapshot = text;
        output = new SelectableTextBlock
        {
            Name = "QuickLookText", FontFamily = new FontFamily("Consolas"),
            Foreground = Brush.Parse(theme.Text), TextWrapping = TextWrapping.Wrap
        };
        viewer = new ScrollViewer { Content = output };
        AutomationProperties.SetName(query, "Filter lines");
        follow.IsChecked = Path.GetExtension(path).Equals(".log", StringComparison.OrdinalIgnoreCase);
        var tools = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12,
            Children = { query, follow } };
        Grid.SetColumn(follow, 1);
        Content = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 10,
            Children = { tools, viewer } };
        Grid.SetRow(viewer, 1);
        query.TextChanging += (_, _) => Render();
        follow.IsCheckedChanged += (_, _) => Follow();
        timer.Tick += Tick;
        Render();
        Follow();
    }

    internal Grid Content { get; }
    internal ScrollViewer Viewer => viewer;

    internal void OnKey(KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            query.Focus();
            query.SelectAll();
        }
        if (e.Key == Key.PageUp && e.KeyModifiers == KeyModifiers.None) follow.IsChecked = false;
    }

    internal static string Filter(string text, string? term)
    {
        if (string.IsNullOrEmpty(term)) return text;
        using var lines = new StringReader(text);
        var result = new System.Text.StringBuilder();
        while (lines.ReadLine() is { } line)
            if (line.Contains(term, StringComparison.OrdinalIgnoreCase)) result.AppendLine(line);
        return result.ToString();
    }

    private void Render()
    {
        var filtered = Filter(snapshot.Text, query.Text);
        output.Text = filtered.Length == 0 ? snapshot.Text.Length == 0 ? "Empty file" : "No matching lines." : filtered;
        status.Text = Caption;
        if (follow.IsChecked == true) Dispatcher.UIThread.Post(() =>
        {
            if (!disposed && follow.IsChecked == true) viewer.ScrollToEnd();
        }, DispatcherPriority.Loaded);
    }

    private string Caption => $"{(follow.IsChecked == true ? "Following" : "Paused")} · {snapshot.Caption}";

    private void Follow()
    {
        status.Text = Caption;
        if (follow.IsChecked != true) { timer.Stop(); return; }
        timer.Start();
        Tick(this, EventArgs.Empty);
    }

    private async void Tick(object? sender, EventArgs e)
    {
        if (reading || disposed || follow.IsChecked != true) return;
        reading = true;
        try
        {
            var next = await Task.Run(() => QuickLookReader.Tail(path));
            if (disposed || follow.IsChecked != true) return;
            if (next != snapshot || status.Text != Caption)
            {
                snapshot = next;
                Render();
            }
            if (snapshot.Kind != QuickTextKind.Log) follow.IsChecked = false;
        }
        catch (Exception failure) when (QuickLook.Expected(failure))
        {
            if (!disposed && follow.IsChecked == true) status.Text = "Waiting for log · " + failure.Message;
        }
        finally { reading = false; }
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        timer.Tick -= Tick;
    }
}
