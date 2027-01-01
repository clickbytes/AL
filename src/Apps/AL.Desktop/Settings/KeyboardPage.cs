using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>What the wheel does with Ctrl, and the one list of keyboard shortcuts.</summary>
internal sealed class KeyboardPage : SettingsPage
{
    private readonly CheckBox ctrlWheelZoom;
    private readonly TextBox filter = new() { Name = "KeyboardCatalogFilter", Watermark = "Find an action or keys" };
    private readonly StackPanel list = new() { Spacing = 3 };
    private readonly KeyboardRow[] rows;
    private readonly TextBlock none;
    private ShortcutSelection keys = ShortcutSelection.Default;
    private DesktopFeatures features;

    internal KeyboardPage(SettingsBrushes brushes) : base("keyboard", brushes)
    {
        ctrlWheelZoom = Option("Zoom terminal text with Ctrl+wheel", "CtrlWheelZoom", "keyboard.ctrlWheelZoom");
        rows = ShortcutCatalog.Actions
            .Select(action => new KeyboardRow(action, brushes, edit => Edit("keyboard.shortcut", edit))).ToArray();
        list.Children.AddRange(rows);
        none = Label("No matching shortcuts", brushes.Muted);
        list.Children.Add(none);
        filter.TextChanged += (_, _) => ApplyFilter();
        AutomationProperties.SetName(filter, "Filter keyboard shortcuts");
        AddSection(null, ctrlWheelZoom, filter, list);
        ShowKeys();
    }

    internal bool IsRecording => rows.Any(row => row.IsRecording);

    internal void ShowFilter(string text) => filter.Text = text;

    protected override Control? Field(string fieldId) => fieldId switch
    {
        "keyboard.shortcuts" => filter,
        "keyboard.ctrlWheelZoom" => ctrlWheelZoom,
        _ => null
    };

    protected override void Render(SettingsPresentation state, bool changed)
    {
        ctrlWheelZoom.IsChecked = state.CtrlWheelZoom;
        var latest = state.Keys ?? ShortcutSelection.Default;
        if (keys == latest && features == state.Features) return;
        features = state.Features;
        keys = latest;
        ShowKeys();
    }

    private void ShowKeys()
    {
        foreach (var row in rows) row.Show(keys);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var terms = (filter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var row in rows)
            row.SetListed(row.Listed.IsAvailable(features) && keys.Found(row.Listed, terms));
        none.IsVisible = !rows.Any(row => row.IsVisible);
    }
}
