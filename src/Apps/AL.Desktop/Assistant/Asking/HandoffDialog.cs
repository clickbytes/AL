using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The person edits a handoff before choosing where it goes.</summary>
internal static class HandoffDialog
{
    /// <returns>The edited text, or null when the person cancels.</returns>
    internal static async Task<string?> ShowAsync(TerminalWindow owner, HandoffDraft draft, IBrush muted)
    {
        var input = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 245,
            MaxLength = 16000, Text = draft.Text };
        var dialog = new Window { Title = "Review handoff", Width = 590, SizeToContent = SizeToContent.Height };
        var next = WorkspaceButtonStyle.CreateAction("Choose destination…", WorkspaceButtonVariant.Primary);
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        next.Click += (_, _) => owner.CloseAlDialog(dialog, true);
        dialog.Content = new StackPanel { Margin = new Thickness(14), Spacing = 10, Children =
        {
            AssistantLook.Label($"{draft.Count} selected · Up to 12,000 characters. Remove sensitive details before " +
                "choosing a destination.", muted),
            input, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, next } }
        }};
        return await owner.ShowAlDialogAsync<bool>(dialog) ? input.Text : null;
    }
}
