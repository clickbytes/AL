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
    private static readonly int[] Scrollbacks = [1_000, 5_000, AL.Session.Contracts.TerminalHistoryPage.Capacity];
    private readonly ComboBox cursorShape = new SettingsComboBox
    {
        Name = "CursorShape", ItemsSource = new[] { "Bar", "Block", "Underline" }
    };
    private readonly CheckBox cursorBlink;
    private readonly ComboBox bell = new SettingsComboBox
    {
        Name = "BellAction", ItemsSource = new[] { "Mark the tab", "Mark the tab and play a sound", "Do nothing" }
    };
    private readonly ComboBox scrollback = new SettingsComboBox
    {
        Name = "ScrollbackLines", ItemsSource = new[] { "1,000", "5,000", "10,000" }
    };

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

        AutomationProperties.SetName(cursorShape, "Cursor shape");
        cursorShape.SelectionChanged += (_, _) =>
        {
            if (cursorShape.SelectedIndex >= 0) Edit("terminal.cursorShape", (CursorShape)cursorShape.SelectedIndex);
        };
        cursorBlink = Option("Blinking cursor", "CursorBlink", "terminal.cursorBlink");
        AddSection("Cursor", Label("Cursor shape", brushes.Text), cursorShape, cursorBlink);

        AutomationProperties.SetName(scrollback, "Lines kept above the screen");
        scrollback.SelectionChanged += (_, _) =>
        {
            if (scrollback.SelectedIndex >= 0) Edit("terminal.scrollback", Scrollbacks[scrollback.SelectedIndex]);
        };
        AddSection("Scrollback", Label("Lines kept above the screen", brushes.Text), scrollback,
            Label("Applies to new terminals.", brushes.Muted));

        AutomationProperties.SetName(bell, "When a program rings the bell");
        bell.SelectionChanged += (_, _) =>
        {
            if (bell.SelectedIndex >= 0) Edit("terminal.bell", (BellAction)bell.SelectedIndex);
        };
        flash = Option("Flash the taskbar when an agent needs attention", "FlashOnAgentAttention",
            "terminal.agentAttention");
        AddSection("Notifications", Label("When a program rings the bell", brushes.Text), bell, flash);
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
        "terminal.cursorShape" => cursorShape,
        "terminal.cursorBlink" => cursorBlink,
        "terminal.bell" => bell,
        "terminal.scrollback" => scrollback,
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
        cursorShape.SelectedIndex = (int)state.CursorShape;
        cursorBlink.IsChecked = state.CursorBlink;
        bell.SelectedIndex = (int)state.Bell;
        scrollback.SelectedIndex = Array.IndexOf(Scrollbacks, state.ScrollbackLines);
    }
}
