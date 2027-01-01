using System.Globalization;
using AL.Session.Contracts;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>
/// The list beside the processor field of a project or a screen: no value of its own, Economical or a value. Only the
/// text of the field is stored, so the list follows that text and fills it.
/// </summary>
internal static class CpuShareChoice
{
    private const int Inherited = 0, Economical = 1, Custom = 2;

    private static int EconomicalPoints => TerminalJobLimits.Economical.CpuBasisPoints!.Value;

    internal static ComboBox For(TextBox field, string name, string label)
    {
        var economical = (EconomicalPoints / 100m).ToString("0.##", CultureInfo.InvariantCulture);
        var choices = new SettingsComboBox
        {
            Name = name,
            ItemsSource = new[] { "Same as Settings", $"Economical · {economical}%", "Custom" }
        };
        AutomationProperties.SetName(choices, label);
        var following = false;
        choices.SelectionChanged += (_, _) =>
        {
            if (following) return;
            switch (choices.SelectedIndex)
            {
                case Inherited: field.Text = ""; break;
                case Economical: field.Text = economical; break;
                case Custom: field.Focus(); break;
            }
        };
        field.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) Follow();
        };
        Follow();
        return choices;

        void Follow()
        {
            following = true;
            choices.SelectedIndex = string.IsNullOrWhiteSpace(field.Text) ? Inherited
                : CpuLimitText.TryRead(field.Text, out var points) && points == EconomicalPoints ? Economical : Custom;
            following = false;
        }
    }
}
