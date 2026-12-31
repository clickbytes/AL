using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed record DockRow<T>(string Title, string Detail, T Target);

// Refresh does not activate a row. Only a pointer tap on a row or Enter follows it.
internal sealed class DockList<T> : DockPanel
{
    private readonly ListBox list;
    private readonly TextBlock summary;
    private IReadOnlyList<DockRow<T>> rows = [];

    internal DockList(string name, IBrush text, IBrush muted, Control action, Func<T, Task> open)
    {
        Margin = new Thickness(5, 6, 6, 6);
        list = new ListBox
        {
            Name = name, Background = Brushes.Transparent, BorderThickness = default, BorderBrush = Brushes.Transparent,
            ItemTemplate = new FuncDataTemplate<DockRow<T>>((row, _) =>
            {
                if (row is null) return new TextBlock();
                var title = WorkspaceStyle.Label(row.Title, text);
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                title.MaxLines = 2;
                var detail = WorkspaceStyle.Label(row.Detail, muted);
                detail.MaxLines = 2;
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                var panel = new StackPanel { Spacing = 2, Children = { title, detail } };
                ToolTip.SetTip(panel, row.Title + "\n" + row.Detail);
                AutomationProperties.SetName(panel, row.Title + " " + row.Detail);
                return panel;
            })
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        summary = WorkspaceStyle.Label("", muted);
        summary.Name = name + "Summary";
        summary.Margin = new Thickness(3, 5);
        SetDock(action, Dock.Top);
        SetDock(summary, Dock.Top);
        Children.Add(action);
        Children.Add(summary);
        Children.Add(list);
        list.Tapped += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext is DockRow<T> row)
                _ = UiCommand.RunAsync(() => open(row.Target), "Open dock item");
        };
        list.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || list.SelectedItem is not DockRow<T> row) return;
            e.Handled = true;
            _ = UiCommand.RunAsync(() => open(row.Target), "Open dock item");
        };
    }

    internal void Update(string label, IReadOnlyList<DockRow<T>> next)
    {
        summary.Text = label;
        if (rows.SequenceEqual(next)) return;
        var selected = list.SelectedItem as DockRow<T>;
        var focused = list.IsKeyboardFocusWithin;
        rows = next;
        list.ItemsSource = rows;
        list.SelectedItem = rows.FirstOrDefault(row => row == selected) ?? rows.FirstOrDefault();
        if (focused && IsEffectivelyVisible) list.Focus();
    }
}
