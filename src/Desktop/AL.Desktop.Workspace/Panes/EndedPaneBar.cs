using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The text of an ended pane and its buttons.</summary>
internal sealed class EndedPaneBar : Border
{
    private readonly TextBlock text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<(Button Button, WorkspaceButtonVariant Variant)> buttons = [];

    internal EndedPaneBar(EndedPane ended, Func<EndedPaneAction, Task> run, string? destination = null)
    {
        Name = "EndedPaneBar";
        Ended = ended;
        Padding = new Thickness(8, 4);
        BorderThickness = new Thickness(0, 0, 0, 1);
        text.Text = ended.Text;
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { text } };
        foreach (var action in ended.Actions)
        {
            var variant = buttons.Count == 0 ? WorkspaceButtonVariant.Primary : WorkspaceButtonVariant.Secondary;
            var button = WorkspaceButtonStyle.CreateThemed(Caption(action), variant, TerminalTheme.All[0]);
            button.Name = "Ended" + action;
            if (action == EndedPaneAction.Reconnect && destination is not null) ToolTip.SetTip(button, destination);
            button.Click += async (_, _) =>
            {
                if (!button.IsEnabled) return;
                button.IsEnabled = false;
                try { await run(action); }
                finally { button.IsEnabled = true; }
            };
            buttons.Add((button, variant));
            row.Children.Add(button);
        }
        Child = row;
    }

    internal EndedPane Ended { get; }

    internal void SetTheme(TerminalTheme theme)
    {
        var colors = new ThemeColors(theme);
        Background = Brush.Parse(theme.Background);
        BorderBrush = Brush.Parse(theme.Border);
        text.Foreground = Brush.Parse(theme.Text);
        foreach (var (button, variant) in buttons)
            WorkspaceButtonStyle.ApplyTheme(button, variant, colors, Color.Parse(theme.Border), colors.Focus);
    }

    private static string Caption(EndedPaneAction action) => action switch
    {
        EndedPaneAction.StartAgain => "Start again",
        EndedPaneAction.NewConversation => "New conversation",
        EndedPaneAction.Reconnect => "Reconnect",
        _ => "Close pane"
    };
}
