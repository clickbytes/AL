using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AL.Desktop;

/// <summary>Temporary view over the opposite list. It never changes the transfer destination.</summary>
internal sealed class FileSideView : Border
{
    private readonly TextBlock title, summary;
    private readonly Border body = new();
    private readonly FilesPalette colors;
    private readonly Func<TerminalTheme> theme;
    private readonly Action<string> navigate;
    private Bitmap? bitmap;
    private string? showing;
    private int revision;
    internal bool Tree { get; private set; }

    internal FileSideView(FilesPalette palette, Func<TerminalTheme> theme, Action close, Action<string> navigate)
    {
        this.theme = theme;
        this.navigate = navigate;
        colors = palette;
        Background = colors.Background;
        BorderBrush = colors.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 4, 8, 8);
        Name = "FilesSideView";
        IsVisible = false;
        title = WorkspaceStyle.Label("", colors.Text);
        title.FontWeight = FontWeight.SemiBold;
        summary = WorkspaceStyle.Label("", colors.Muted);
        summary.Name = "FilesPreviewSummary";
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        summary.TextWrapping = TextWrapping.NoWrap;
        summary.Margin = new Thickness(2, 6, 0, 0);
        summary.IsVisible = false;
        DockPanel.SetDock(summary, Dock.Bottom);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var dismiss = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        dismiss.Name = "FilesCloseSide";
        dismiss.Height = 26;
        dismiss.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
        dismiss.Foreground = colors.Muted;
        AutomationProperties.SetName(dismiss, "Back to both folders");
        ToolTip.SetTip(dismiss, "Back to both folders · Esc");
        dismiss.Click += (_, _) => close();
        DockPanel.SetDock(dismiss, Dock.Right);
        var bar = new Border
        {
            Child = new DockPanel { Children = { dismiss, title } }, Margin = new Thickness(0, 0, 0, 9),
            BorderBrush = colors.Border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(2, 0, 0, 4)
        };
        DockPanel.SetDock(bar, Dock.Top);
        Child = new DockPanel { Children = { bar, summary, body } };
    }

    internal void Close()
    {
        revision++;
        showing = null;
        IsVisible = false;
        Clear();
    }

    private void Clear()
    {
        body.Child = null;
        summary.IsVisible = false;
        summary.Text = "";
        ToolTip.SetTip(title, null);
        bitmap?.Dispose();
        bitmap = null;
    }

    internal void Open(FilePanel source, bool tree, bool onRight)
    {
        Close();
        Tree = tree;
        Grid.SetColumn(this, onRight ? 2 : 0);
        IsVisible = true;
        Update(source);
    }

    internal void Update(FilePanel source)
    {
        if (!IsVisible) return;
        var path = Tree ? source.Folder : source.Current is { IsFolder: false } row ? row.Path : null;
        if (path == showing && body.Child is not null) return;
        showing = path;
        var ticket = ++revision;
        Clear();
        title.Text = Tree ? "Folder tree" : "Preview";
        if (path is null)
        {
            body.Child = WorkspaceStyle.Label("Select a file to preview it.", colors.Muted);
            return;
        }
        ToolTip.SetTip(title, path);
        if (Tree)
        {
            var root = Node(path, ticket);
            var view = new TreeView { Name = "FilesTree", Items = { root } };
            AutomationProperties.SetName(view, "Folders · Enter to open");
            view.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || view.SelectedItem is not TreeViewItem { Tag: string folder }) return;
                e.Handled = true;
                navigate(folder);
            };
            body.Child = view;
            root.IsExpanded = true;
            return;
        }
        title.Text = Path.GetFileName(path);
        body.Child = WorkspaceStyle.Label("Loading preview…", colors.Muted);
        _ = UiCommand.RunAsync(() => PreviewAsync(path, ticket), "Show file preview");
    }

    private async Task PreviewAsync(string path, int ticket)
    {
        try
        {
            await Task.Delay(130);
            if (ticket != revision) return;
            var document = await Task.Run(() => QuickLookReader.Load(path));
            using var image = document as QuickImage;
            if (ticket != revision) return;
            bitmap = QuickLook.ImageBitmap(image);
            summary.Text = document.Summary;
            summary.IsVisible = !string.IsNullOrEmpty(summary.Text) && summary.Text != "Preview";
            ToolTip.SetTip(summary, summary.Text);
            body.Child = QuickLook.Content(document, theme(), bitmap, sidePreview: true);
        }
        catch (Exception failure) when (QuickLook.Expected(failure))
        {
            if (ticket == revision) body.Child = WorkspaceStyle.Label(failure.Message, colors.Muted);
        }
    }

    private TreeViewItem Node(string path, int ticket)
    {
        var label = Path.GetFileName(path);
        var header = WorkspaceStyle.Label(label.Length == 0 ? path : label, colors.Text);
        header.DoubleTapped += (_, e) => { e.Handled = true; navigate(path); };
        ToolTip.SetTip(header, path);
        var item = new TreeViewItem { Header = header, Tag = path, Items = { "Loading…" } };
        var started = false;
        item.PropertyChanged += (_, change) =>
        {
            if (change.Property != TreeViewItem.IsExpandedProperty || !item.IsExpanded || started) return;
            started = true;
            _ = UiCommand.RunAsync(async () =>
            {
                try
                {
                    var entries = await Task.Run(() => LocalFiles.Read(path).Entries
                        .Where(x => x.IsFolder && !x.IsParent).Take(501).ToArray());
                    if (ticket != revision) return;
                    item.Items.Clear();
                    foreach (var entry in entries.Take(500)) item.Items.Add(Node(entry.Path, ticket));
                    if (entries.Length > 500) item.Items.Add("First 500 folders · Open folder for all");
                }
                catch (Exception failure) when (FileLocations.CanReport(failure))
                {
                    if (ticket != revision) return;
                    item.Items.Clear();
                    item.Items.Add(failure.Message);
                }
            }, "Read folders");
        };
        return item;
    }
}
