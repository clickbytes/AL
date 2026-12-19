using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record WorkspaceCommand(string Title, string Shortcut, Func<Task> Execute, string Aliases = "")
{
    public bool Matches(string query) => query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(word => Title.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            Aliases.Contains(word, StringComparison.OrdinalIgnoreCase));
}

internal sealed class CommandPalette : Border
{
    private readonly TextBox search = new() { Name = "PaletteInput", Watermark = "Find a command or session", FontSize = 13, MinHeight = 0, Height = 28, Padding = new Thickness(8, 3) };
    private readonly ListBox results = new() { Name = "PaletteResults", MaxHeight = 374, SelectionMode = SelectionMode.Single };
    private readonly TextBlock empty = new() { Text = "No matching commands", Margin = new Thickness(8), Name = "PaletteEmpty" };
    private WorkspaceCommand[] commands = [];
    private WorkspaceCommand[] filtered = [];
    private IBrush accent = Brush.Parse("#91DEC5");
    private IBrush selection = Brushes.Transparent;
    private bool running;
    public event Action? Dismissed;

    public CommandPalette()
    {
        IsVisible = false;
        Background = Brush.Parse("#66000000");
        Child = new Border
        {
            MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8, 28, 8, 0), CornerRadius = new CornerRadius(0),
            BoxShadow = BoxShadows.Parse("0 6 20 0 #66000000"), BorderThickness = new Thickness(1),
            BorderBrush = Brush.Parse("#45505D"), Padding = new Thickness(0),
            Child = new StackPanel { Spacing = 0, Children = { search, results, empty } }
        };
        SizeChanged += (_, e) => results.MaxHeight = Math.Min(374, e.NewSize.Height * 0.55);
        search.CornerRadius = new CornerRadius(0);
        search.BorderThickness = new Thickness(0, 0, 0, 1);
        search.BorderBrush = accent;
        results.SelectionChanged += (_, e) =>
        {
            foreach (var row in e.RemovedItems.OfType<ListBoxItem>()) row.ClearValue(BackgroundProperty);
            foreach (var row in e.AddedItems.OfType<ListBoxItem>()) row.Background = selection;
        };
        search.TextChanged += (_, _) => Filter();
        PointerPressed += (_, e) => { if (e.Source == this) Dismiss(); };
    }

    public void SetColors(IBrush surface, IBrush border, IBrush text, IBrush foregroundAccent, IBrush selected)
    {
        selection = selected;
        var panel = (Border)Child!;
        panel.Background = surface; panel.BorderBrush = border;
        search.Background = surface; search.Foreground = text;
        results.Background = surface; results.Foreground = text;
        empty.Foreground = text; search.BorderBrush = accent = foregroundAccent;
    }

    public void Open(IEnumerable<WorkspaceCommand> items)
    {
        if (running) return;
        commands = items.DistinctBy(command => command.Title, StringComparer.OrdinalIgnoreCase).ToArray();
        search.Text = "";
        Filter();
        IsVisible = true;
        search.Focus();
    }

    private void Filter()
    {
        if (!IsVisible && commands.Length == 0) return;
        var query = search.Text?.Trim() ?? "";
        filtered = commands.Where(command => command.Matches(query))
            .OrderByDescending(command => command.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        results.Items.Clear();
        foreach (var command in filtered)
        {
            var hint = new TextBlock { Text = command.Shortcut, Foreground = accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
            ToolTip.SetTip(hint, command.Shortcut);
            DockPanel.SetDock(hint, Dock.Right);
            var title = new TextBlock { Text = command.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(title, command.Title);
            var row = new ListBoxItem
            {
                Name = "PaletteResult", Height = WorkspaceStyle.RowHeight, MinHeight = 0, Padding = new Thickness(8, 0), FontSize = WorkspaceStyle.FontSize,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new DockPanel { Children = { hint, title } }
            };
            row.Tapped += async (_, _) => await RunAsync(command);
            results.Items.Add(row);
        }
        empty.IsVisible = filtered.Length == 0;
        results.IsVisible = filtered.Length > 0;
        results.SelectedIndex = filtered.Length > 0 ? 0 : -1;
        if (filtered.Length > 0) results.ScrollIntoView(0);
    }

    public async Task HandleAsync(KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter or Key.Up or Key.Down or Key.Tab)) return;
        e.Handled = true;
        if (e.Key == Key.Escape) { Dismiss(); return; }
        if (filtered.Length == 0) return;
        if (e.Key == Key.Enter)
        {
            if (!running && results.SelectedIndex >= 0) await RunAsync(filtered[results.SelectedIndex]);
            return;
        }
        var delta = e.Key is Key.Up || e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
        var count = filtered.Length;
        results.SelectedIndex = (results.SelectedIndex + delta + count) % count;
        results.ScrollIntoView(results.SelectedIndex);
    }

    private async Task RunAsync(WorkspaceCommand command)
    {
        if (!IsVisible || running) return;
        running = true;
        try
        {
            Dismiss();
            await command.Execute();
        }
        finally { running = false; }
    }

    public void Dismiss()
    {
        if (!IsVisible) return;
        IsVisible = false;
        commands = filtered = [];
        results.Items.Clear();
        Dismissed?.Invoke();
    }
}
