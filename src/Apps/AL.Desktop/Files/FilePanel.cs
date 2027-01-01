using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>The cursor selects one row for opening. Marks select files for a batch operation.</summary>
internal sealed class FilePanel : Border
{
    private readonly TextBox location = new();
    private readonly ListBox list = new() { Background = Brushes.Transparent, BorderThickness = default, Focusable = true };
    private readonly TextBlock count;
    private readonly BusyIndicator reading;
    private readonly FilesPalette colors;
    private readonly HashSet<string> marks = new(StringComparer.Ordinal);
    private FileEntry[] entries = [];

    internal string? Folder { get; private set; }
    internal FileEntry? Current => list.SelectedItem as FileEntry;
    internal bool Editing => location.IsKeyboardFocusWithin;
    internal bool InList => list.IsKeyboardFocusWithin;
    internal string? Address => location.Text;
    internal event Action<FilePanel>? Activated;
    internal event Action<FilePanel>? OpenRequested;
    internal event Action<FilePanel>? BrowseRequested;
    internal event Action<Control, bool>? MenuRequested;

    internal FilePanel(string side, FilesPalette colors)
    {
        this.colors = colors;
        BorderThickness = new Thickness(1);
        BorderBrush = colors.Border;
        Background = colors.Background;
        Padding = new Thickness(4);
        location.Name = "Files" + side + "Path";
        location.Watermark = @"C:\";
        AutomationProperties.SetName(location, side + " folder. Press Enter to open.");
        location.LostFocus += (_, _) => location.Text = Folder;
        var browse = WorkspaceButtonStyle.CreateOutline(WorkspaceStyle.Icon(WorkspaceIcon.FolderOpen),
            colors.Text, colors.Border, "Files" + side + "Browse");
        browse.Height = WorkspaceStyle.FieldHeight;
        browse.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetName(browse, $"Choose {side.ToLowerInvariant()} folder");
        ToolTip.SetTip(browse, "Choose folder…");
        browse.Click += (_, _) => BrowseRequested?.Invoke(this);
        DockPanel.SetDock(browse, Dock.Right);
        reading = new BusyIndicator(colors.Accent, location) { Name = $"Files{side}Loading" };
        var path = new DockPanel { Children = { browse, reading } };
        list.Name = "Files" + side + "List";
        AutomationProperties.SetName(list, side + " files");
        list.Foreground = colors.Text;
        list.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.HeightProperty, 25d),
                new Setter(ListBoxItem.MinHeightProperty, 0d),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(6, 0)),
                new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        });
        list.ItemTemplate = new FuncDataTemplate<FileEntry>((entry, _) => entry is null ? new TextBlock() : Row(entry));
        list.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            var pointer = e.TryGetPosition(list, out var point);
            if (pointer)
            {
                var row = (list.InputHitTest(point) as Visual)?.FindAncestorOfType<ListBoxItem>(true);
                list.SelectedItem = row?.DataContext as FileEntry;
            }
            FocusList();
            RequestMenu(pointer);
        };
        list.DoubleTapped += (_, e) =>
        {
            if (e.Source is not Visual source || source.FindAncestorOfType<ListBoxItem>(true) is null ||
                source.FindAncestorOfType<CheckBox>(true) is not null) return;
            e.Handled = true;
            OpenRequested?.Invoke(this);
        };
        count = WorkspaceStyle.Label("", colors.Muted);
        count.Margin = new Thickness(6, 4, 0, 0);
        DockPanel.SetDock(path, Dock.Top);
        DockPanel.SetDock(count, Dock.Bottom);
        Child = new DockPanel { Children = { path, count, list } };
        GotFocus += (_, _) => Activated?.Invoke(this);
        PointerPressed += (_, _) => Activated?.Invoke(this);
    }

    internal IDisposable Reading(string folder) => reading.Begin($"Reading {folder}…", animate: false);

    internal void Highlight(bool active)
    {
        BorderBrush = active ? colors.Accent : colors.Border;
        location.Background = active ? colors.Selected : colors.Surface;
        location.Foreground = active ? colors.Text : colors.Muted;
        count.Foreground = active ? colors.Accent : colors.Muted;
    }

    internal void EditPath()
    {
        location.Focus();
        location.SelectAll();
    }

    internal void RequestMenu(bool pointer = false)
    {
        Activated?.Invoke(this);
        var anchor = list.SelectedIndex >= 0 ? list.ContainerFromIndex(list.SelectedIndex) : null;
        MenuRequested?.Invoke(anchor ?? list, pointer);
    }

    internal void FocusList()
    {
        if (list.SelectedIndex >= 0)
        {
            list.ScrollIntoView(list.SelectedIndex);
            if (list.ContainerFromIndex(list.SelectedIndex)?.Focus() == true) return;
        }
        list.Focus();
    }

    // Both presentations keep the same cursor and marks. Subsequent reads validate the folder again.
    internal void CopyFrom(FilePanel source)
    {
        if (source.Folder is not { } folder || source == this) return;
        Folder = folder;
        marks.Clear();
        marks.UnionWith(source.marks);
        Show(new FolderListing(folder, [.. source.entries]), source.Current?.Path);
    }

    internal void Show(FolderListing listing, string? select = null)
    {
        var same = string.Equals(Folder, listing.Folder, StringComparison.OrdinalIgnoreCase);
        select ??= same ? Current?.Path : Folder;
        if (!same) marks.Clear();
        entries = listing.Entries;
        marks.IntersectWith(entries.Where(item => !item.IsFolder).Select(item => item.Path));
        Folder = listing.Folder;
        location.Text = Folder;
        location.CaretIndex = Folder.Length;
        list.ItemsSource = entries;
        list.SelectedItem = entries.FirstOrDefault(e => e.Path == select)
            ?? entries.FirstOrDefault(e => string.Equals(e.Path, select, StringComparison.OrdinalIgnoreCase))
            ?? entries.FirstOrDefault(e => !e.IsParent) ?? entries.FirstOrDefault();
        if (list.SelectedItem is not null) list.ScrollIntoView(list.SelectedIndex);
        UpdateCount();
    }

    internal string[] Selection(bool filesOnly = false)
    {
        if (marks.Count > 0) return entries.Where(e => marks.Contains(e.Path)).Select(e => e.Path).ToArray();
        return Current is { IsParent: false } row && !(filesOnly && row.IsFolder) ? [row.Path] : [];
    }

    internal void ToggleMark()
    {
        if (Current is not { IsFolder: false } item) return;
        var marked = !marks.Contains(item.Path);
        SetMark(item, marked);
        var box = list.ContainerFromIndex(list.SelectedIndex)?.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault();
        if (box is not null) box.IsChecked = marked;
        if (list.SelectedIndex + 1 < entries.Length) list.SelectedIndex++;
        FocusList();
    }

    private void SetMark(FileEntry item, bool marked)
    {
        if (marked) marks.Add(item.Path);
        else marks.Remove(item.Path);
        UpdateCount();
    }

    private void UpdateCount()
    {
        var total = entries.Count(entry => !entry.IsParent);
        count.Text = $"{total:N0} {(total == 1 ? "item" : "items")}  ·  {marks.Count:N0} marked";
    }

    private Grid Row(FileEntry entry)
    {
        Control marker;
        if (entry.IsFolder)
        {
            marker = WorkspaceStyle.Icon(entry.IsParent ? WorkspaceIcon.ChevronUp : WorkspaceIcon.FolderOpen);
            marker.HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            var box = new CheckBox { IsChecked = marks.Contains(entry.Path), Focusable = false, MinWidth = 0, MinHeight = 0 };
            AutomationProperties.SetName(box, "Mark " + entry.Name);
            box.Click += (_, _) => { SetMark(entry, box.IsChecked == true); FocusList(); };
            marker = box;
        }
        var name = new TextBlock
        {
            Text = entry.Name, Foreground = entry.IsFolder ? colors.Accent : colors.Text, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ToolTip.SetTip(name, entry.Name);
        var size = new TextBlock
        {
            Text = entry.IsFolder ? "" : entry.Size switch
            {
                < 1024 => $"{entry.Size} B",
                < 1024 * 1024 => $"{entry.Size / 1024d:N1} KB",
                _ => $"{entry.Size / 1048576d:N1} MB"
            },
            Foreground = colors.Muted, VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(size, 2);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("24,*,Auto"), ColumnSpacing = 6,
            Children = { marker, name, size }
        };
    }
}
