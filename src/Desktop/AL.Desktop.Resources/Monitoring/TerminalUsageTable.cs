using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The running terminals and what they use. It shows rows and reports what the person picks.</summary>
internal sealed class TerminalUsageTable : StackPanel
{
    private const string Columns = "2*,2*,60,72,66,66";
    private const string MemoryMeaning = "Memory committed now, which is not the same as RAM in use.";
    internal static readonly TimeSpan OrderHold = TimeSpan.FromSeconds(3);

    private sealed record Row(ListBoxItem Item, TextBlock[] Cells);

    private readonly ListBox list = new() { Name = "ResourceTerminals", Background = Brushes.Transparent };
    private readonly Dictionary<Guid, Row> rows = [];
    private readonly IBrush text;
    private IReadOnlyList<Guid> order = [];
    private long ordered;
    private bool showing;

    internal event Action<Guid?>? Selected;
    internal event Action<Guid>? Opened;

    internal TerminalUsageTable(IBrush text, IBrush muted, IBrush border)
    {
        this.text = text;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(12, 0) };
        string[] names = ["Name", "Session and screen", "CPU", "Memory", "Processes", "CPU limit"];
        for (var column = 0; column < names.Length; column++)
        {
            var label = WorkspaceStyle.Label(names[column], muted);
            if (names[column] == "Memory") ToolTip.SetTip(label, MemoryMeaning);
            Grid.SetColumn(label, column);
            header.Children.Add(label);
        }
        AutomationProperties.SetName(list, "Running terminals");
        // A virtualizing panel does not show a row again that is taken out and put back in another place.
        list.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel());
        list.BorderBrush = border;
        list.BorderThickness = new Thickness(0, 1);
        list.SelectionChanged += (_, _) =>
        {
            if (!showing) Selected?.Invoke(SelectedSession);
        };
        list.DoubleTapped += (_, _) => Open();
        list.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Open();
        };
        Children.Add(WorkspaceStyle.SectionHeading("Running terminals", text));
        Children.Add(header);
        Children.Add(list);
    }

    private Guid? SelectedSession => (list.SelectedItem as ListBoxItem)?.Tag as Guid?;

    private void Open()
    {
        if (SelectedSession is { } session) Opened?.Invoke(session);
    }

    /// <summary>Highest CPU first. Between two sorts the rows stay where they are and new ones come last.</summary>
    internal static IReadOnlyList<Guid> Order(IReadOnlyList<TerminalUsageRow> read, IReadOnlyList<Guid> previous,
        bool sort)
    {
        var byCpu = read.OrderByDescending(row => row.CpuBasisPoints ?? -1).Select(row => row.Session).ToArray();
        if (sort) return byCpu;
        var kept = previous.Where(id => byCpu.Contains(id)).ToArray();
        return [.. kept, .. byCpu.Except(kept)];
    }

    internal void Show(IReadOnlyList<TerminalUsageRow> read, Guid? selected)
    {
        var now = Stopwatch.GetTimestamp();
        // No row moves away from under the pointer or the keyboard.
        var held = list.IsPointerOver || list.IsKeyboardFocusWithin;
        var sort = order.Count == 0 || !held && Stopwatch.GetElapsedTime(ordered, now) >= OrderHold;
        if (sort) ordered = now;
        order = Order(read, order, sort);
        showing = true;
        foreach (var gone in rows.Keys.Except(order).ToArray())
        {
            list.Items.Remove(rows[gone].Item);
            rows.Remove(gone);
        }
        var focused = list.IsKeyboardFocusWithin;
        var moved = false;
        var values = read.ToDictionary(row => row.Session);
        for (var index = 0; index < order.Count; index++)
        {
            var value = values[order[index]];
            if (!rows.TryGetValue(value.Session, out var row)) rows.Add(value.Session, row = Create(value.Session));
            Write(row, value);
            if (index < list.Items.Count && ReferenceEquals(list.Items[index], row.Item)) continue;
            list.Items.Remove(row.Item);
            list.Items.Insert(index, row.Item);
            moved = true;
        }
        list.SelectedItem = selected is { } id && rows.TryGetValue(id, out var current) ? current.Item : null;
        showing = false;
        if (focused && moved) (list.SelectedItem as ListBoxItem)?.Focus();
    }

    private Row Create(Guid session)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns) };
        var cells = new TextBlock[6];
        for (var column = 0; column < cells.Length; column++)
        {
            var cell = WorkspaceStyle.Label("", text);
            cell.TextWrapping = TextWrapping.NoWrap;
            cell.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(cell, column);
            grid.Children.Add(cells[column] = cell);
        }
        return new(new ListBoxItem { Content = grid, Tag = session, MinHeight = WorkspaceStyle.RowHeight }, cells);
    }

    private static void Write(Row row, TerminalUsageRow value)
    {
        var limit = value.Snapshot?.LocalCpuBasisPoints;
        string[] texts =
        [
            value.Name, value.Place,
            value.CpuBasisPoints is { } cpu ? ResourceFormatting.Share(cpu) : "—",
            value.CommitBytes is { } bytes ? ResourceFormatting.Bytes(bytes) : "—",
            value.Processes?.ToString() ?? "—",
            limit is { State: AL.Session.Contracts.ResourceReadingState.Known, Value: { } cap }
                ? ResourceFormatting.Share(cap)
                : limit is { State: AL.Session.Contracts.ResourceReadingState.Unconfigured } ? "No limit" : "—"
        ];
        for (var column = 0; column < texts.Length; column++)
            if (row.Cells[column].Text != texts[column]) row.Cells[column].Text = texts[column];
        ToolTip.SetTip(row.Cells[0], value.Shell.Equals("ssh", StringComparison.OrdinalIgnoreCase)
            ? "Shows the local SSH client only." : value.Name);
        AutomationProperties.SetName(row.Item, $"{value.Name}, {value.Place}");
    }
}
