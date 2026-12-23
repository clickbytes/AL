using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The existing text and button styles, with the colours of the Settings page.</summary>
internal sealed record AgentPageControls(IBrush Text, IBrush Muted, IBrush Accent, IBrush Border)
{
    internal Button Button(string content, string name, Func<Task> action, string? accessibleName = null)
    {
        var button = WorkspaceButtonStyle.CreateOutline(content, Text, Border, name);
        button.Margin = new Avalonia.Thickness(0, 0, 6, 0);
        AutomationProperties.SetName(button, accessibleName ?? content.TrimEnd('…'));
        button.Click += async (_, _) => await UiCommand.RunAsync(action, "Manage agent accounts");
        return button;
    }

    internal TextBlock Heading(string value) => new()
    {
        Text = value, Foreground = Text, FontSize = WorkspaceStyle.FontSize, FontWeight = FontWeight.SemiBold,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
    };

    internal TextBlock Label(string value, IBrush color) => WorkspaceStyle.Label(value, color);

    internal TextBlock Error(string name)
    {
        var error = Label("", Accent);
        error.Name = name;
        error.IsVisible = false;
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
        return error;
    }

    internal static void Show(TextBlock block, string? message)
    {
        block.Text = message ?? "";
        block.IsVisible = !string.IsNullOrEmpty(message);
    }
}
