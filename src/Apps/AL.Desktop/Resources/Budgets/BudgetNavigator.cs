using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

internal sealed class BudgetNavigator : DockPanel
{
    private readonly TextBox search = new() { Name = "BudgetSearch", Watermark = "Find project or session", FontSize = 13 };
    private readonly StackPanel rows = new() { Spacing = 2 };
    private readonly StackPanel filters = new() { Orientation = Orientation.Horizontal, Spacing = 5 };
    private readonly HashSet<string> folded = new(StringComparer.OrdinalIgnoreCase);
    private readonly IBrush primary, muted, accent, divider;
    private readonly BudgetSelection selection;
    private BudgetTarget[] items = [];
    private Dictionary<Guid, WorkspaceBudget> policies = [];
    private BudgetTarget? current;
    private string filter = "All";
    internal event Action<Guid>? Choose;
    internal event Action<Guid>? FocusScreen;

    internal BudgetNavigator(BudgetSelection selection, Button refresh, IBrush text, IBrush secondary, IBrush highlight, IBrush border)
    {
        this.selection = selection;
        (primary, muted, accent, divider) = (text, secondary, highlight, border);
        Margin = new Thickness(12);
        var header = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 12),
            Children = { Strip(Label("Projects & sessions", text), border, refresh), search, filters } };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollEdgeShadows(new ScrollViewer { Content = rows }));
        foreach (var name in new[] { "All", "Open", "Saved" })
        {
            var button = WorkspaceButtonStyle.CreateOutline(name, text, border, "BudgetFilter" + name);
            button.Click += (_, _) => { filter = name; Render(); };
            filters.Children.Add(button);
        }
        search.TextChanged += (_, _) => Render();
    }

    internal void ShowItems(BudgetTarget[] targets, Dictionary<Guid, WorkspaceBudget> saved, BudgetTarget? active)
    {
        items = targets;
        policies = saved;
        current = active;
        if (active is not null) folded.Remove(Project(active));
        Render();
    }

    private string Project(BudgetTarget item) => policies.GetValueOrDefault(item.Id)?.Project ?? "";

    private Button Row(string caption, string detail, int depth, bool active, Action click, string? name = null)
    {
        var label = Label(caption, active ? accent : primary);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        if (depth == 0 || active) label.FontWeight = FontWeight.SemiBold;
        var hint = Label(detail, muted);
        SetDock(hint, Dock.Right);
        var button = new Button
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6 + depth * 12, 4, 5, 4), Background = Brushes.Transparent,
            BorderThickness = new Thickness(2, 0, 0, 0), BorderBrush = active ? accent : Brushes.Transparent,
            Content = new DockPanel { Children = { hint, label } }
        };
        WorkspaceButtonStyle.Mark(button, WorkspaceButtonVariant.Ghost);
        ToolTip.SetTip(button, caption);
        Avalonia.Automation.AutomationProperties.SetName(button, caption + " " + detail);
        button.Click += (_, _) => click();
        rows.Children.Add(button);
        return button;
    }

    private void Render()
    {
        rows.Children.Clear();
        foreach (var control in filters.Children.OfType<Button>())
            control.BorderBrush = Equals(control.Content, filter) ? accent : divider;
        var query = search.Text?.Trim() ?? "";
        var visible = items.Where(i => filter == "All" || i.Live == (filter == "Open"))
            .Where(i => i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (Project(i) is { Length: > 0 } project ? project : "Unassigned").Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var duplicates = items.GroupBy(i => i.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var group in visible.GroupBy(Project, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key))
        {
            var key = group.Key;
            var closed = folded.Contains(key) && query.Length == 0;
            Row((closed ? "▸  " : "▾  ") + (key == "" ? "Unassigned" : key), group.Count().ToString(), 0, false,
                () => { if (!folded.Add(key)) folded.Remove(key); Render(); });
            if (closed) continue;
            foreach (var item in group.OrderByDescending(i => i.Live).ThenBy(i => i.Name))
            {
                var name = duplicates.Contains(item.Name) ? $"{item.Name} · {item.Id.ToString("N")[..6]}" : item.Name;
                var active = current?.Id == item.Id;
                Row((selection.Dirty(item.Id) ? "• " : "") + name, item.Live ? "Open" : "Saved",
                    1, active, () => Choose?.Invoke(item.Id), $"BudgetSession_{item.Id:N}");
                if (active)
                    foreach (var screen in current!.Screens)
                        Row(screen.Title, screen.Terminals.Length == 1 ? "1 terminal" : $"{screen.Terminals.Length} terminals", 2, false, () => FocusScreen?.Invoke(screen.Id),
                            $"BudgetScreen_{screen.Id:N}");
            }
        }
        if (rows.Children.Count == 0) rows.Children.Add(Label("No matching sessions", muted));
    }
}
