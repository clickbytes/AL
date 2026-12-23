using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The existing text and button styles, with the colours of the Settings page.</summary>
internal sealed record AgentPageControls(IBrush Text, IBrush Muted, IBrush Accent, IBrush Border)
{
    // The colours of the default theme until the page follows those of its window.
    internal SolidColorBrush Warning { get; } = new(new ThemeColors(TerminalTheme.Carbon).Warning);
    internal SolidColorBrush Danger { get; } = new(new ThemeColors(TerminalTheme.Carbon).Danger);

    internal void FollowAlertColors(SolidColorBrush warning, SolidColorBrush danger)
    {
        Warning.Bind(SolidColorBrush.ColorProperty, warning.GetObservable(SolidColorBrush.ColorProperty));
        Danger.Bind(SolidColorBrush.ColorProperty, danger.GetObservable(SolidColorBrush.ColorProperty));
    }

    /// <param name="main">The action that the page leads to, drawn in the accent colour.</param>
    internal Button Button(string content, string name, Func<Task> action, string? accessibleName = null,
        WorkspaceIcon? icon = null, bool main = false)
    {
        var button = WorkspaceButtonStyle.CreateOutline(content, main ? Accent : Text, main ? Accent : Border, name);
        button.Margin = new Avalonia.Thickness(0, 0, 6, 0);
        AutomationProperties.SetName(button, accessibleName ?? content.TrimEnd('…'));
        if (icon is { } picture) WorkspaceButtonStyle.SetIcon(button, picture);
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
        var error = Label("", Danger);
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
