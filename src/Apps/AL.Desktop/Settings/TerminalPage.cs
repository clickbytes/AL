using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>What a pane shows about itself, and how an agent asks for attention.</summary>
internal sealed class TerminalPage : SettingsPage
{
    private readonly Dictionary<FooterItems, CheckBox> footer = [];
    private readonly CheckBox graphs;
    private readonly ComboBox readings = new SettingsComboBox
    {
        Name = "ResourceHeaderMode", ItemsSource = new[] { "Off", "Values", "Values and charts" }
    };
    private readonly CheckBox flash;
    private readonly CheckBox copyOnSelect;
    private readonly CheckBox rightClickPaste;

    internal TerminalPage(SettingsBrushes brushes) : base("terminal", brushes)
    {
        var row = new WrapPanel { ItemSpacing = 18, LineSpacing = 4 };
        foreach (var (item, label, fieldId) in new[]
                 {
                     (FooterItems.Folder, "Folder", "terminal.footer.folder"),
                     (FooterItems.Git, "Git branch", "terminal.footer.gitBranch"),
                     (FooterItems.Cpu, "Processor use", "terminal.footer.cpu"),
                     (FooterItems.Memory, "Memory use", "terminal.footer.memory")
                 })
        {
            var option = Option(label, $"Footer{item}", fieldId);
            footer.Add(item, option);
            row.Children.Add(option);
        }
        graphs = Option("Small graphs beside processor and memory", "ShowResourceGraphs", "terminal.footer.graphs");
        row.Children.Add(graphs);
        AddSection("Below each pane (footer)", row);

        AutomationProperties.SetName(readings, "Resource readings");
        readings.SelectionChanged += (_, _) =>
        {
            if (readings.SelectedIndex >= 0) Edit("terminal.header.resources", (ResourceHeaderMode)readings.SelectedIndex);
        };
        AddSection("In the pane header", Label("Resource readings", brushes.Text), readings);

        copyOnSelect = Option("Copy text when you select it", "CopyOnSelect", "terminal.copyOnSelect");
        rightClickPaste = Option("Paste with a right click", "RightClickPaste", "terminal.rightClickPaste");
        AddSection("Mouse and clipboard", copyOnSelect, new StackPanel
        {
            Children = { rightClickPaste, Label("Shift+right click opens the menu.", brushes.Muted) }
        });

        flash = Option("Flash the taskbar when an agent needs attention", "FlashOnAgentAttention",
            "terminal.agentAttention");
        AddSection("Notifications", flash);
    }

    protected override Control? Field(string fieldId) => fieldId switch
    {
        "terminal.footer.folder" => footer[FooterItems.Folder],
        "terminal.footer.gitBranch" => footer[FooterItems.Git],
        "terminal.footer.cpu" => footer[FooterItems.Cpu],
        "terminal.footer.memory" => footer[FooterItems.Memory],
        "terminal.footer.graphs" => graphs,
        "terminal.header.resources" => readings,
        "terminal.agentAttention" => flash,
        "terminal.copyOnSelect" => copyOnSelect,
        "terminal.rightClickPaste" => rightClickPaste,
        _ => null
    };

    protected override void Render(SettingsPresentation state, bool changed)
    {
        foreach (var (item, option) in footer) option.IsChecked = !state.HiddenFooter.HasFlag(item);
        graphs.IsChecked = state.ShowResourceGraphs;
        readings.SelectedIndex = (int)state.ResourceHeader;
        flash.IsChecked = state.FlashOnAgentAttention;
        copyOnSelect.IsChecked = state.CopyOnSelect;
        rightClickPaste.IsChecked = state.RightClickPaste;
    }
}
