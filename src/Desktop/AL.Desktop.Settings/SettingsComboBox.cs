using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>
/// A list of Settings. What it shows is saved at once, so while it is closed the wheel scrolls the page, and the
/// arrow keys open the list instead of choosing.
/// </summary>
internal sealed class SettingsComboBox : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsDropDownOpen) base.OnPointerWheelChanged(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (IsDropDownOpen || e.KeyModifiers.HasFlag(KeyModifiers.Alt) || e.Key is not (Key.Up or Key.Down))
        {
            base.OnKeyDown(e);
            return;
        }
        IsDropDownOpen = true;
        e.Handled = true;
    }

    // Typing the first letters of a choice would choose it.
    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (IsDropDownOpen) base.OnTextInput(e);
    }
}
