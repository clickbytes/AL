using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// A list of one setting whose choices come from the session host. Without a connection it shows the stored value
/// only and offers to reconnect.
/// </summary>
internal sealed class SettingsChoiceList : StackPanel
{
    private readonly ComboBox choices;
    private readonly TextBlock status;
    private readonly Button reconnect;
    private string[] labels = [];
    private bool showing;

    internal event Action<int>? Selected;
    internal event Action? ReconnectRequested;

    internal SettingsChoiceList(string label, string name, IBrush text, IBrush muted, IBrush border,
        Button? extra = null)
    {
        Spacing = 4;
        choices = new SettingsComboBox { Name = name, MinWidth = 210 };
        AutomationProperties.SetName(choices, label);
        choices.SelectionChanged += (_, _) =>
        {
            if (!showing && choices.SelectedIndex >= 0) Selected?.Invoke(choices.SelectedIndex);
        };
        status = new TextBlock
        {
            Name = name + "Status", Foreground = muted, FontSize = WorkspaceStyle.FontSize,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, IsVisible = false
        };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        reconnect = WorkspaceButtonStyle.CreateOutline("Reconnect", text, border, name + "Reconnect");
        AutomationProperties.SetName(reconnect, "Reconnect to the session host");
        reconnect.IsVisible = false;
        reconnect.Click += (_, _) => ReconnectRequested?.Invoke();

        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { choices } };
        if (extra is not null) row.Children.Add(extra);
        Children.Add(new TextBlock { Text = label, Foreground = text, FontSize = WorkspaceStyle.FontSize });
        Children.Add(row);
        Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { status, reconnect } });
    }

    internal Control Field => choices;

    /// <param name="note">What the choices cannot say, for example why they could not be read.</param>
    internal void Show(IReadOnlyList<string> shown, int selected, bool connected, string? note = null)
    {
        showing = true;
        // The same items are kept, so that an open list does not close under the person.
        if (!labels.SequenceEqual(shown))
        {
            labels = shown.ToArray();
            choices.ItemsSource = labels;
        }
        choices.SelectedIndex = selected;
        showing = false;
        choices.IsEnabled = connected;
        status.Text = connected ? note : "Connect to the session host to choose.";
        status.IsVisible = !string.IsNullOrEmpty(status.Text);
        reconnect.IsVisible = !connected;
    }
}
