using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The last prompt is a hint. It can be stale, particularly in scrollback.</summary>
internal static class LocationFolderDialog
{
    internal static Task<string?> ResolveAsync(TerminalWindow owner, string path, string? hint, Func<Task<string?>> browse)
    {
        var folder = new TextBox { Name = "LocationBase", Text = hint ?? "", Watermark = "Choose a local folder" };
        AutomationProperties.SetName(folder, "Base folder");
        var pick = WorkspaceButtonStyle.CreateAction("Browse…", WorkspaceButtonVariant.Secondary);
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var accept = WorkspaceButtonStyle.CreateAction("Use folder", WorkspaceButtonVariant.Primary);
        accept.IsDefault = true;
        cancel.IsCancel = true;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { folder, pick } };
        Grid.SetColumn(pick, 1);
        var target = new TextBlock { Name = "LocationResolved", TextWrapping = TextWrapping.Wrap };
        var dialog = new Window
        {
            Title = "Resolve relative path", Width = 560, SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10, Children =
                {
                    new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = "Check the folder used when this line was printed.", TextWrapping = TextWrapping.Wrap },
                    row, target,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { cancel, accept } }
                }
            }
        };
        string? resolved = null;
        void Update()
        {
            resolved = LocalLocation.Resolve(path, folder.Text);
            accept.IsEnabled = resolved is not null;
            target.Text = resolved ?? "Enter a full local folder path.";
        }
        folder.TextChanged += (_, _) => Update();
        pick.Click += async (_, _) =>
        {
            if (await browse() is { } selected && owner.IsAlDialogOpen(dialog)) folder.Text = selected;
        };
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        accept.Click += (_, _) =>
        {
            Update();
            if (resolved is not null) owner.CloseAlDialog(dialog, resolved);
        };
        Update();
        return owner.ShowAlDialogAsync<string?>(dialog, () => { folder.Focus(); folder.SelectAll(); });
    }
}
