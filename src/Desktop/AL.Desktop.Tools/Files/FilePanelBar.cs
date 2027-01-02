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
        DockPanel.SetDock(up, Dock.Left);
        var pick = Make("Browse", WorkspaceStyle.Icon(WorkspaceIcon.FolderOpen), "Choose folder…", browse);
        DockPanel.SetDock(pick, Dock.Right);
        address.Children.Add(up);
        address.Children.Add(pick);
        address.Children.Add(Reading);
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
        Children.Add(address);

        back = Make("Back", "←", "Back · Alt+Left", () => owner.Travel(-1));
        next = Make("Forward", "→", "Forward · Alt+Right", () => owner.Travel(1));
        hidden = Make("Hidden", "Hidden", "Show or hide hidden entries", () => owner.ShowHidden = !owner.ShowHidden);
        var find = Make("Find", "Find", "Find by name · Ctrl+F · Subfolders · Alt+F7 · Contents · Alt+Shift+F7", () => owner.Find());
        WorkspaceButtonStyle.SetIcon(find, WorkspaceIcon.Search);
        find.BorderBrush = palette.Accent;
        find.BorderThickness = new Thickness(1, 1, 1, 2);
        find.Foreground = palette.Accent;
        find.Background = palette.Selected;
        newTab = Make("NewTab", "+", "New folder tab", () => owner.ChangeTab());
        newTab.IsEnabled = false;
        var tools = new WrapPanel { Children = { back, next, find, hidden } };
        if (side != "Dock") tools.Children.Add(newTab);
        results = Make("BackToResults", "Back to results", "Back to results · Alt+Left", () => owner.Travel(-1));
        results.IsVisible = false;
        tools.Children.Add(results);
        Children.Add(tools);
        Children.Add(owner.Finder);
        var headers = new Grid { ColumnDefinitions = new("*,76,98"), ColumnSpacing = 3 };
        foreach (var order in new[] { FileOrder.Name, FileOrder.Size, FileOrder.Modified })
        {
            var button = Make("Sort" + order, order.ToString(), "Sort by " + order, () => owner.Sort(order));
            Grid.SetColumn(button, (int)order);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            sorts[order] = button;
            headers.Children.Add(button);
        }
        Children.Add(headers);
    }

    private Button Make(string id, object content, string label, Action click)
    {
        var b = WorkspaceButtonStyle.CreateOutline(content, palette.Text, palette.Border, prefix + id);
        b.Click += (_, _) => click();
        b.Margin = new Thickness(0, 0, 2, 0);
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
                if (i == 2) AddCrumb(Make("MorePath", "…", folder, Edit), GridLength.Auto);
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
            // Pin the drive and reserve most of the remaining width for the leaf, even in a narrow dock.
            AddCrumb(crumb, i == 1 ? GridLength.Auto : new GridLength(current ? 2 : 1, GridUnitType.Star));
        }
        ToolTip.SetTip(trail, folder);

        void AddCrumb(Button crumb, GridLength width)
        {
            crumb.ClipToBounds = true;
            crumb.MinWidth = 0;
            crumb.Padding = new Thickness(5, 0);
            crumb.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(crumb, trail.ColumnDefinitions.Count);
            trail.ColumnDefinitions.Add(new ColumnDefinition(width));
            trail.Children.Add(crumb);
        }
    }

    internal void UpdateSort(FileOrder order, bool descending)
    {
        foreach (var (key, button) in sorts)
            button.Content = key.ToString() + (order == key ? descending ? " ↓" : " ↑" : "");
        hidden.Content = owner.ShowHidden ? "✓ Hidden" : "Hidden";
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
