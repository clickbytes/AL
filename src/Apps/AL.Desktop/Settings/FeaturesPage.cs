using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class FeaturesPage : SettingsPage
{
    private readonly Dictionary<string, ToggleSwitch> switches = new(StringComparer.Ordinal);

    internal FeaturesPage(SettingsBrushes brushes) : base("features", brushes)
    {
        Children.Add(Label("Choose the tools available in all windows. Turning a tool off keeps its settings.",
            brushes.Muted));
        foreach (var group in FeatureOption.All.GroupBy(item =>
                     item.Feature is DesktopFeature.AskAl or DesktopFeature.Stt ? "Assistant and voice" : "Terminal tools"))
            AddSection(group.Key, group.Select(Row).ToArray());
    }

    private Control Row(FeatureOption option)
    {
        var hint = option.Feature == DesktopFeature.Stt && !VoiceProcess.Installed
            ? "Install the local STT package to use the microphone. Opening AL never starts recording."
            : option.Hint;
        var title = Label(option.Label, Brushes.Text);
        title.FontWeight = FontWeight.SemiBold;
        var copy = new StackPanel
        {
            Spacing = 2, Margin = new Thickness(0, 0, 12, 0),
            Children = { title, Label(hint, Brushes.Muted) }
        };
        var toggle = new ToggleSwitch
        {
            Name = "Feature" + option.Feature, OnContent = "On", OffContent = "Off",
            Foreground = Brushes.Text, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(toggle, option.Label);
        AutomationProperties.SetHelpText(toggle, hint);
        toggle.IsCheckedChanged += (_, _) => Edit(option.FieldId, toggle.IsChecked == true);
        switches.Add(option.FieldId, toggle);
        Grid.SetColumn(toggle, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { copy, toggle } };
    }

    protected override Control? Field(string fieldId) => switches.GetValueOrDefault(fieldId);

    protected override void Render(SettingsPresentation state, bool changed)
    {
        foreach (var option in FeatureOption.All)
            switches[option.FieldId].IsChecked = state.Features.IsEnabled(option.Feature);
    }
}
