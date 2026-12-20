using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

internal enum SettingsLeaveChoice { KeepEditing, Apply, Discard }

internal static class SettingsLeaveDialog
{
    internal static Task<SettingsLeaveChoice> ShowAsync(TerminalWindow owner)
    {
        var theme = owner.DialogTheme;
        var host = AlDialogHost.For(owner);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = new Window
        {
            Title = "Unsaved settings", Width = 370, SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 16,
                Children = { new TextBlock { Text = "Apply your changes before leaving Settings?",
                    Foreground = Avalonia.Media.Brush.Parse(theme.Text) }, actions }
            }
        };
        Button Choice(string label, SettingsLeaveChoice choice, WorkspaceButtonVariant variant)
        {
            var button = WorkspaceButtonStyle.CreateThemed(label, variant, theme);
            button.Name = "SettingsLeave" + choice;
            button.Margin = new Thickness(4, 0, 0, 0);
            button.Click += (_, _) => host.Close(dialog, choice);
            actions.Children.Add(button);
            return button;
        }
        var keep = Choice("Keep editing", SettingsLeaveChoice.KeepEditing, WorkspaceButtonVariant.Secondary);
        Choice("Discard", SettingsLeaveChoice.Discard, WorkspaceButtonVariant.Secondary);
        Choice("Apply", SettingsLeaveChoice.Apply, WorkspaceButtonVariant.Primary);
        return host.ShowAsync<SettingsLeaveChoice>(dialog, theme, () => keep.Focus());
    }
}
