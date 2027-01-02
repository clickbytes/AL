using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class AssistantReview
{
    internal static Task<bool> ShowAsync(IDialogs dialogs, string title, string text, string? action,
        AssistantDialog? owner = null)
    {
        var dialog = new Window { Title = title, Width = 580, Height = 410 };
        var dismiss = WorkspaceButtonStyle.CreateAction(action is null ? "Close" : "Cancel", WorkspaceButtonVariant.Secondary);
        dismiss.IsCancel = true;
        dismiss.Click += (_, _) => dialogs.Close(dialog);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { dismiss } };
        if (action is not null)
        {
            var accept = WorkspaceButtonStyle.CreateAction(action, WorkspaceButtonVariant.Primary);
            accept.Name = "AssistantReviewAccept";
            accept.Click += (_, _) => dialogs.Close(dialog, true);
            buttons.Children.Add(accept);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        var body = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, Text = text };
        ScrollViewer.SetVerticalScrollBarVisibility(body, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        dialog.Content = new DockPanel { Margin = new Thickness(14), Children = { buttons, body } };
        return (owner ?? new AssistantDialog(dialogs)).ShowAsync(dialog, () => dismiss.Focus());
    }
}
