using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record WorkspaceRestoreSelection(WorkspaceSnapshot Snapshot, Guid? PaneId);

internal static class WorkspaceSnapshotDialog
{
    public static Task<string?> NameAsync(IDialogs dialogs, string title = "Save layout",
        string label = "Layout name", string action = "Save", string? initial = null)
    {
        var input = new TextBox
        {
            Name = "WorkspaceSnapshotName", Watermark = label
        };
        AutomationProperties.SetName(input, label);
        var validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);
        var (cancel, save) = CreateDialogActions(dialogs, "SaveWorkspaceSnapshot", action);
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children = { input, validation, DialogButtons(cancel, save) }
        };
        var dialog = CreateDialog(title, 360, content);
        dialog.SizeToContent = SizeToContent.Height;
        input.TextChanged += (_, _) =>
        {
            save.IsEnabled = ValidName(input.Text);
            validation.Text = save.IsEnabled ? "" : $"Use 1–{WorkspaceSnapshot.MaximumNameLength} characters without control characters.";
        };
        if (initial is not null) input.Text = initial;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        save.Click += (_, _) =>
        {
            if (ValidName(input.Text)) dialogs.Close(dialog, input.Text!.Trim());
        };
        return dialogs.ShowAsync<string?>(dialog, () => { input.Focus(); input.SelectAll(); }, cancelOutside: true);
    }

    public static Task<(string Name, string? MarkerId)?> NameWithMarkerAsync(IDialogs dialogs, string title,
        string label, string action, string? initial, string? markerId, string? description = null)
    {
        var input = new TextBox { Name = "WorkspaceSnapshotName", Watermark = label };
        AutomationProperties.SetName(input, label);
        var marker = new WorkspaceMarkerPicker(markerId);
        var validation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);
        var (cancel, save) = CreateDialogActions(dialogs, "SaveWorkspaceSnapshot", action);
        var content = new StackPanel { Margin = new Thickness(16), Spacing = 10,
            Children = { input, marker, validation, DialogButtons(cancel, save) } };
        if (description is not null)
            content.Children.Insert(0, new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap });
        var dialog = CreateDialog(title, 360, content);
        dialog.SizeToContent = SizeToContent.Height;
        input.TextChanged += (_, _) =>
        {
            save.IsEnabled = ValidName(input.Text);
            validation.Text = save.IsEnabled ? "" : $"Use 1–{WorkspaceSnapshot.MaximumNameLength} characters without control characters.";
        };
        if (initial is not null) input.Text = initial;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        save.Click += (_, _) =>
        {
            if (ValidName(input.Text)) dialogs.Close(dialog, (input.Text!.Trim(), marker.SelectedMarkerId));
        };
        return dialogs.ShowAsync<(string Name, string? MarkerId)?>(dialog,
            () => { input.Focus(); input.SelectAll(); }, cancelOutside: true);
    }

    private static bool ValidName(string? text) => text?.Trim() is { Length: > 0 and <= WorkspaceSnapshot.MaximumNameLength } name &&
        !name.Any(char.IsControl);

    private static Window CreateDialog(string title, int width, Control content) => new()
    {
        Title = title, Width = width, CanResize = false, ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = content
    };

    private static (Button Cancel, Button Accept) CreateDialogActions(IDialogs dialogs, string acceptName, string action)
    {
        var theme = dialogs.Theme;
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        cancel.IsCancel = true;
        var accept = WorkspaceButtonStyle.CreateThemed(action, WorkspaceButtonVariant.Primary, theme);
        accept.Name = acceptName;
        accept.IsDefault = true;
        accept.IsEnabled = false;
        cancel.Padding = accept.Padding = new Thickness(10, 0);
        return (cancel, accept);
    }

    private static StackPanel DialogButtons(Button cancel, Button accept) => new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
        Children = { cancel, accept }
    };
}
