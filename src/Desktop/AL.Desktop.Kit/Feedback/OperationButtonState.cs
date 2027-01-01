using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

internal static partial class OperationButtonState
{
    internal static void SetLabel(Button button, string idleLabel, string? busyLabel, TextBlock? label = null,
        string? idleAutomationName = null)
    {
        var value = busyLabel ?? idleLabel;
        if (label is not null) label.Text = value;
        else if (FindLabel(button.Content) is { } text) text.Text = value;
        else button.Content = value;
        AutomationProperties.SetName(button, busyLabel ?? idleAutomationName ?? idleLabel);
    }

    internal static TextBlock? FindLabel(object? content) => content switch
    {
        TextBlock text => text,
        WorkspaceButtonStyle.GlyphLabel row => row.Label,
        _ => null
    };
}
