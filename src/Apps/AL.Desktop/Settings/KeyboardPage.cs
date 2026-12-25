using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The keyboard shortcuts and what the wheel does with Ctrl.</summary>
internal sealed class KeyboardPage : SettingsPage
{
    private readonly TextBlock shortcutsValue = new() { Name = "SettingsShortcutsValue" };
    private readonly Button editShortcuts;
    private readonly CheckBox ctrlWheelZoom;
    private readonly TextBox filter = new() { Name = "KeyboardCatalogFilter", Watermark = "Find an action, shortcut or scope" };
    private readonly StackPanel rows = new() { Spacing = 3 };
    private string index = "";

    internal event Func<Task>? ChooseShortcuts;

    internal KeyboardPage(SettingsBrushes brushes) : base("keyboard", brushes)
    {
        editShortcuts = WorkspaceButtonStyle.CreateOutline("Edit shortcuts…", brushes.Text, brushes.Border,
            "SettingsShortcuts");
        WorkspaceButtonStyle.SetIcon(editShortcuts, WorkspaceIcon.Keyboard);
        editShortcuts.Click += async (_, _) =>
        {
            if (ChooseShortcuts is { } choose) await choose();
        };
        ctrlWheelZoom = Option("Zoom terminal text with Ctrl+wheel", "CtrlWheelZoom", "keyboard.ctrlWheelZoom");
        filter.TextChanged += (_, _) => RenderRows();
        AutomationProperties.SetName(filter, "Filter keyboard shortcuts");
        AddSection(null, ShortcutsRow(), ctrlWheelZoom, filter, rows);
    }

    protected override Control? Field(string fieldId) => fieldId switch
    {
        "keyboard.shortcuts" => editShortcuts,
        "keyboard.ctrlWheelZoom" => ctrlWheelZoom,
        _ => null
    };

    protected override void Render(SettingsPresentation state, bool changed)
    {
        ctrlWheelZoom.IsChecked = state.CtrlWheelZoom;
        shortcutsValue.Text = state.Shortcuts;
        if (index == state.KeyboardIndex) return;
        index = state.KeyboardIndex;
        RenderRows();
    }

    private Control ShortcutsRow()
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        shortcutsValue.FontSize = WorkspaceStyle.FontSize;
        shortcutsValue.Foreground = Brushes.Muted;
        shortcutsValue.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(new StackPanel
        {
            Spacing = 3, Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Label("Edit shortcuts", Brushes.Text), shortcutsValue }
        });
        editShortcuts.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(editShortcuts, 1);
        row.Children.Add(editShortcuts);
        return row;
    }

    private void RenderRows()
    {
        rows.Children.Clear();
        var terms = (filter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in index.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t', 2);
            if (parts.Length != 2 || !terms.All(term => line.Contains(term, StringComparison.OrdinalIgnoreCase))) continue;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var chord = Label(parts[1], Brushes.Muted);
            AutomationProperties.SetName(row, $"{parts[0]} {parts[1]}");
            Grid.SetColumn(chord, 1);
            row.Children.Add(Label(parts[0], Brushes.Text));
            row.Children.Add(chord);
            rows.Children.Add(row);
        }
        if (terms.Length > 0 && rows.Children.Count == 0)
            rows.Children.Add(Label("No matching shortcuts", Brushes.Muted));
    }
}
