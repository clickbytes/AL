using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class FileDetails(IDialogs dialogs, Func<bool> current)
{
    internal async Task<string?> RenameAsync(FileEntry entry)
    {
        if (entry.IsParent || !current()) return null;
        var name = new TextBox { Name = "FilesRename", Text = entry.Name, MaxLength = 255 };
        AutomationProperties.SetName(name, "New name");
        var save = Button("Rename", primary: true);
        var cancel = Button("Cancel");
        var error = Label("");
        error.IsVisible = false;
        var dialog = new Window
        {
            Title = entry.IsFolder ? "Rename folder" : "Rename file", Width = 480,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10,
                Children = { Label(entry.Path), name, error, Actions(cancel, save) }
            }
        };
        save.IsDefault = true;
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        save.Click += (_, _) =>
        {
            try
            {
                LocalTree.CheckName(name.Text ?? "");
                dialogs.Close(dialog, name.Text);
            }
            catch (IOException failure)
            {
                error.Text = failure.Message;
                error.IsVisible = true;
                name.Focus();
            }
        };
        var chosen = await dialogs.ShowAsync<string?>(dialog, () =>
        {
            name.Focus();
            name.SelectionStart = 0;
            var dot = entry.Name.LastIndexOf('.');
            name.SelectionEnd = !entry.IsFolder && dot > 0 ? dot : entry.Name.Length;
        });
        if (chosen is null || chosen == entry.Name || !current()) return null;
        return await Task.Run(() => LocalTree.Rename(entry, chosen));
    }

    internal async Task PropertiesAsync(FileEntry entry)
    {
        if (entry.IsParent || !current()) return;
        var details = await Task.Run(() =>
        {
            if (entry.IsFolder) LocalFiles.CheckFolder(entry.Path);
            else LocalFiles.CheckFile(entry.Path);
            FileSystemInfo item = entry.IsFolder ? new DirectoryInfo(entry.Path) : new FileInfo(entry.Path);
            var kind = item is FileInfo file ? $"File · {file.Length:N0} bytes" : "Folder";
            return $"{kind}\n\n{item.FullName}\n\nModified  {item.LastWriteTime:G}\nCreated  {item.CreationTime:G}\n" +
                $"Attributes  {item.Attributes}";
        });
        if (!current()) return;
        var close = Button("Close");
        close.IsCancel = true;
        var dialog = new Window
        {
            Title = "Properties", Width = 520,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { Label(details), Actions(close) } }
        };
        close.Click += (_, _) => dialogs.Close(dialog);
        await dialogs.ShowAsync<bool>(dialog, () => close.Focus());
    }

    private Button Button(string text, bool primary = false) => WorkspaceButtonStyle.CreateThemed(text,
        primary ? WorkspaceButtonVariant.Primary : WorkspaceButtonVariant.Secondary, dialogs.Theme);

    private TextBlock Label(string text) => new SelectableTextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(dialogs.Theme.Text)
    };

    private static StackPanel Actions(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        foreach (var button in buttons) row.Children.Add(button);
        return row;
    }
}
