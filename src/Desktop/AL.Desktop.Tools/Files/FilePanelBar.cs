using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class FilePanelBar : StackPanel
{
    private readonly FilePanel owner;
    private readonly FilesPalette palette;
    private readonly Grid headers = new();
    private readonly Button find;
    private readonly Grid trail = new() { ClipToBounds = true };
    private readonly Button back, next, up, hidden, results;
    private readonly Dictionary<FileOrder, Button> sorts = [];
    internal TextBox Address { get; }
    internal BusyIndicator Reading { get; }
    private readonly string prefix;
    private readonly ComboBox tabs;
    private readonly DockPanel tabBar;
    private readonly Button newTab;
    private bool updatingTabs;
    private int displayedTab;

    internal FilePanelBar(FilePanel owner, string side, FilesPalette palette, Action browse)
    {
        this.owner = owner;
        this.palette = palette;
        prefix = "Files" + side;
        Spacing = 3;
        Address = new() { Name = prefix + "Path", Watermark = @"C:\", IsVisible = false };
        AutomationProperties.SetName(Address, side + " folder. Press Enter to open.");
        Address.LostFocus += (_, _) => EndEdit();
        var edit = Make("Edit", WorkspaceStyle.Icon(WorkspaceIcon.Rename), "Edit path · Ctrl+L", Edit);
        var crumbs = new Grid { ColumnDefinitions = new("*,Auto"), ClipToBounds = true, Children = { trail, edit } };
        Grid.SetColumn(edit, 1);
        Reading = new BusyIndicator(palette.Accent, new Grid { Children = { crumbs, Address } }) { Name = prefix + "Loading" };
        var address = new DockPanel();
        up = Make("Up", WorkspaceStyle.Icon(WorkspaceIcon.ChevronUp), "Up one folder · Backspace", owner.Up);
        var pick = Make("Browse", WorkspaceStyle.Icon(WorkspaceIcon.FolderOpen), "Choose folder…", browse);
        DockPanel.SetDock(pick, Dock.Right);

        tabs = new ComboBox
        {
            Name = prefix + "Tabs", MinWidth = 0, MinHeight = 24, Height = 26,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(tabs, side + " folder tabs");
        tabs.SelectionChanged += SelectTab;
        var close = Make("CloseTab", WorkspaceStyle.Icon(WorkspaceIcon.Close), "Close folder tab", () => owner.ChangeTab(close: true));
        DockPanel.SetDock(close, Dock.Right);
        tabBar = new DockPanel { IsVisible = false, Children = { close, tabs } };
        Children.Add(tabBar);
        back = Make("Back", WorkspaceStyle.Icon(WorkspaceIcon.ArrowLeft), "Back · Alt+Left", () => owner.Travel(-1));
        next = Make("Forward", WorkspaceStyle.Icon(WorkspaceIcon.ArrowRight), "Forward · Alt+Right", () => owner.Travel(1));
        hidden = Make("Hidden", WorkspaceStyle.Icon(WorkspaceIcon.EyeOff), "Show hidden entries", () => owner.ShowHidden = !owner.ShowHidden);
        find = Make("Find", WorkspaceStyle.Icon(WorkspaceIcon.Search), "Find · Ctrl+F · Subfolders · Alt+F7 · Contents · Alt+Shift+F7", () => owner.Find());
        find.Foreground = palette.Accent;
        newTab = Make("NewTab", WorkspaceStyle.Icon(WorkspaceIcon.Plus), "New folder tab", () => owner.ChangeTab());
        newTab.IsEnabled = false;
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { find, hidden } };
        if (side != "Dock") tools.Children.Add(newTab);
        results = Make("BackToResults", "Back to results", "Back to results · Alt+Left", () => owner.Travel(-1));
        results.IsVisible = false;

        // Reserve room for the leaf in the dock and on the narrow side of a split.
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Children = { back, next, up } };
        address.Children.Add(pick);
        address.Children.Add(Reading);
        var toolbar = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"), RowDefinitions = new("Auto,Auto"),
            Children = { navigation, address, tools }
        };
        Grid.SetColumn(tools, 2);
        Grid.SetColumn(address, 1);
        SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 435;
            Grid.SetRow(navigation, narrow ? 1 : 0);
            Grid.SetRow(tools, narrow ? 1 : 0);
            Grid.SetColumn(address, narrow ? 0 : 1);
            Grid.SetColumnSpan(address, narrow ? 3 : 1);
        };
        Children.Add(toolbar);
        Children.Add(results);
        Children.Add(owner.Finder);
        headers.ColumnSpacing = FileColumns.Spacing;
        headers.Margin = new Thickness(0, 0, FileColumns.Inset, 0);
        headers.ColumnDefinitions = FileColumns.Create(false, false);
        foreach (var order in new[] { FileOrder.Name, FileOrder.Size, FileOrder.Modified })
        {
            var button = Make("Sort" + order, order.ToString(), "Sort by " + order, () => owner.Sort(order));
            Grid.SetColumn(button, 2 + (int)order);
            button.HorizontalContentAlignment = order == FileOrder.Name ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            button.Padding = default;
            button.FontSize = 11;
            button.Height = 22;
            button.IsVisible = order != FileOrder.Modified;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            sorts[order] = button;
            headers.Children.Add(button);
        }
        Children.Add(new Border
        {
            Child = headers, BorderBrush = palette.Border, BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 0, 0, 2)
        });
    }

    private Button Make(string id, object content, string label, Action click)
    {
        var b = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        b.Name = prefix + id;
        b.Foreground = palette.Muted;
        b.Content = content;
        b.Height = 26;
        b.Padding = new Thickness(6, 0);
        b.Click += (_, _) => click();
        AutomationProperties.SetName(b, label);
        ToolTip.SetTip(b, label);
        return b;
    }

    internal bool DismissTabs()
    {
        if (!tabs.IsDropDownOpen) return false;
        tabs.IsDropDownOpen = false;
        return true;
    }

    internal void UpdatePath(string folder, FileTabs state)
    {
        var history = state.History;
        updatingTabs = true;
        try
        {
            tabBar.IsVisible = state.Count > 1;
            newTab.IsEnabled = state.Count < FileTabs.Limit;
            tabs.ItemsSource = state.Titles(folder).ToArray();
            tabs.SelectedIndex = displayedTab = state.Active;
            ToolTip.SetTip(tabs, folder);
        }
        finally { updatingTabs = false; }
        back.IsEnabled = history.Previous is not null;
        next.IsEnabled = history.Next is not null;
        results.IsVisible = history.Previous?.Query is not null;
        up.IsEnabled = Path.GetDirectoryName(folder) is not null;
        EndEdit();
        trail.Children.Clear();
        trail.ColumnDefinitions.Clear();
        var stack = new Stack<string>();
        for (string? p = folder; p is not null; p = Path.GetDirectoryName(p)) stack.Push(p);
        var i = 0;
        foreach (var path in stack)
        {
            i++;
            if (stack.Count > 3 && i > 1 && i <= stack.Count - 2)
            {
                if (i == 2) AddCrumb(Make("MorePath", "…", folder, Edit), false);
                continue;
            }
            var part = i == 1 ? path : Path.GetFileName(path);
            var current = i == stack.Count;
            var label = new TextBlock
            {
                Text = part, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = current ? palette.Accent : palette.Text,
                FontWeight = current ? FontWeight.SemiBold : FontWeight.Normal
            };
            var crumb = Make("Crumb" + i, label, path, () => owner.Navigate(path));
            AddCrumb(crumb, current);
        }
        ToolTip.SetTip(trail, folder);

        void AddCrumb(Button crumb, bool current)
        {
            if (trail.Children.Count != 0)
            {
                var separator = WorkspaceStyle.Icon(WorkspaceIcon.ChevronRight);
                separator.Opacity = 0.55;
                Grid.SetColumn(separator, trail.ColumnDefinitions.Count);
                trail.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                trail.Children.Add(separator);
            }
            crumb.ClipToBounds = true;
            crumb.HorizontalAlignment = HorizontalAlignment.Left;
            crumb.MinWidth = 0;
            crumb.Padding = new Thickness(2, 0);
            crumb.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(crumb, trail.ColumnDefinitions.Count);
            var column = new ColumnDefinition(current ? GridLength.Star : GridLength.Auto);
            if (!current && trail.Children.Count > 0) column.MaxWidth = Math.Clamp(Bounds.Width * 0.12, 32, 96);
            trail.ColumnDefinitions.Add(column);
            trail.Children.Add(crumb);
        }
    }

    internal void UpdateSort(FileOrder order, bool descending, bool details)
    {
        FileColumns.Update(headers.ColumnDefinitions, details, owner.Recursive);
        foreach (var (key, button) in sorts)
        {
            button.IsVisible = key != FileOrder.Modified || details;
            button.Foreground = order == key ? palette.Text : palette.Muted;
            var arrow = descending ? "↓" : "↑";
            button.Content = order != key ? key.ToString() : key == FileOrder.Name ? $"{key} {arrow}" : $"{arrow} {key}";
        }
        var tip = owner.ShowHidden ? "Hide hidden entries" : "Show hidden entries";
        hidden.Content = WorkspaceStyle.Icon(owner.ShowHidden ? WorkspaceIcon.Eye : WorkspaceIcon.EyeOff);
        hidden.Foreground = owner.ShowHidden ? palette.Accent : palette.Muted;
        AutomationProperties.SetName(hidden, tip);
        ToolTip.SetTip(hidden, tip);
        find.Background = owner.Searching ? palette.Selected : Brushes.Transparent;
    }

    private void SelectTab(object? sender, SelectionChangedEventArgs args)
    {
        if (updatingTabs || tabs.SelectedIndex < 0) return;
        var next = tabs.SelectedIndex;
        updatingTabs = true;
        try { tabs.SelectedIndex = displayedTab; }
        finally { updatingTabs = false; }
        owner.ChangeTab(next);
    }

    internal void Edit()
    {
        Address.IsVisible = true;
        Address.Focus();
        Address.SelectAll();
    }

    internal void EndEdit()
    {
        Address.Text = owner.Folder;
        Address.IsVisible = false;
    }
}
