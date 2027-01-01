using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// A tool's control lives for the lifetime of the window, including moves between groups.
internal sealed class WorkspaceToolDock : Grid
{
    private readonly Dictionary<string, (IDockTool Tool, Button Tab)> pages = [];
    private string[] ids;
    private readonly Dictionary<string, Button> railButtons = [];
    private readonly IReadOnlyList<IDockTool> catalog;
    // The tool that the split puts alone above, and the one that shows first below. Without both there is no split.
    private readonly IDockTool? alone, beside;
    private readonly Grid groups = new() { RowDefinitions = new("*,Auto,*"), Margin = new Thickness(5, 0, 0, 0) };
    private readonly DockGroup upper, lower;
    private readonly DockGrip divider;
    private readonly Button pin, split;
    private readonly IBrush text, accent, selected;
    private bool compact;
    private WorkspaceDockSnapshot layout;
    private bool Divided => layout.Lower is not null && !compact;
    private double AvailableHeight => Math.Max(1, groups.Bounds.Height - divider.Height);
    internal bool Pinned => layout.Pinned;
    internal bool MenuOpen => pages.Values.Any(p => p.Tab.ContextMenu?.IsOpen == true);
    internal IReadOnlyList<IDockTool> Tools { get; private set; }
    internal string Current => layout.View;
    internal IDockTool CurrentTool => pages[Current].Tool;
    internal bool Shows(string view) => Current == view || Divided &&
        (layout.Upper.Selected == view || layout.Lower!.Selected == view);
    /// <summary>The tools that are on screen when the dock is.</summary>
    internal IEnumerable<IDockTool> Shown => Tools.Where(tool => Shows(tool.Id));
    internal event Action<bool>? Changed;
    internal event Action<double>? WidthRequested;
    internal event Action? Dismissed;
    internal event Action<string>? RevealRequested;
    internal Control Rail { get; }
    private readonly StackPanel railTabs = new() { Spacing = 3 };

    internal WorkspaceToolDock(IReadOnlyList<IDockTool> tools, IBrush foreground, IBrush highlight, IBrush selection,
        IBrush border)
    {
        (text, accent, selected) = (foreground, highlight, selection);
        catalog = Tools = tools;
        ids = [.. tools.Select(tool => tool.Id)];
        alone = tools.FirstOrDefault(tool => tool.Place == DockPlace.Alone);
        beside = tools.FirstOrDefault(tool => tool.Place == DockPlace.Beside);
        layout = DockLayout.Default(ids);
        upper = new DockGroup(text, border, accent);
        lower = new DockGroup(text, border, accent);
        var close = IconButton("DockClose", "Close right dock", WorkspaceIcon.Close);
        close.Click += (_, _) => Dismissed?.Invoke();
        split = IconButton("DockSplit", SplitCaption, WorkspaceIcon.SplitDown);
        split.Click += (_, _) => Change(layout.Lower is null ? Divide() : layout.Join(), focus: true);
        pin = WorkspaceButtonStyle.CreateOutline("Auto-hide", text, border, "DockPin");
        pin.Click += (_, _) => TogglePin();
        upper.Actions.Children.Add(split);
        upper.Actions.Children.Add(pin);
        upper.Actions.Children.Add(close);
        var join = IconButton("DockJoin", "Join groups", WorkspaceIcon.ChevronUp);
        join.Click += (_, _) => Change(layout.Join(), focus: true);
        lower.Actions.Children.Add(join);
        divider = new DockGrip("DockDivider", false, border, () => upper.Bounds.Height, () => AvailableHeight / 2,
            value => Change(layout with { SplitPercent = Math.Clamp((int)Math.Round(100 * value / AvailableHeight),
                WorkspaceDockSnapshot.MinimumSplit, WorkspaceDockSnapshot.MaximumSplit) }));
        SetRow(divider, 1);
        SetRow(lower, 2);
        groups.Children.Add(upper);
        groups.Children.Add(divider);
        groups.Children.Add(lower);
        Children.Add(groups);
        Children.Add(new DockGrip("DockResize", true, border, () => Bounds.Width,
            () => WorkspaceDockSnapshot.DefaultWidth, value => WidthRequested?.Invoke(value)));
        Rail = BuildRail(border);
        foreach (var tool in tools)
        {
            var (id, page) = (tool.Id, tool.View);
            var tab = ToolButton("Dock", tool);
            tab.Click += (_, _) => ShowPage(id);
            tab.GotFocus += (_, _) => Activate(id);
            tab.KeyDown += (_, e) => Navigate(id, e);
            page.GotFocus += (_, _) => Activate(id);
            page.AddHandler(PointerPressedEvent, (_, _) => Activate(id), RoutingStrategies.Tunnel);
            pages.Add(id, (tool, tab));
        }
        _ = new DockTabDrag(this, upper.Tabs, lower.Tabs, accent, DropTab);
        Render(regroup: true);
    }

    internal void FocusTab() => pages[Current].Tab.Focus();
    internal void ShowPage(string page)
    {
        if (ids.Contains(page)) Change(layout.SelectTab(page));
    }

    internal void SetFeatures(DesktopFeatures features)
    {
        var enabled = catalog.Where(tool => CommandFeatures.IsEnabled("dock.show", features, tool.Name())).ToArray();
        if (Tools.SequenceEqual(enabled)) return;
        var refocus = IsKeyboardFocusWithin && !enabled.Contains(CurrentTool);
        Tools = enabled;
        ids = [.. enabled.Select(tool => tool.Id)];
        Change(layout.Fit(ids), refocus);
    }
    internal WorkspaceDockSnapshot Capture(int width, bool visible) => layout with { Width = width, Visible = visible };

    internal bool IsDefault(WorkspaceDockSnapshot snapshot) => DockLayout.IsDefault(snapshot, ids);

    internal void Restore(WorkspaceDockSnapshot snapshot)
    {
        layout = snapshot.Fit(ids);
        Render(regroup: true);
    }

    internal void SetCompact(bool value)
    {
        if (compact == value) return;
        compact = value;
        Render(regroup: true);
    }

    private bool Dividable => alone is not null && beside is not null && Tools.Contains(alone) && Tools.Contains(beside);
    private string SplitCaption => Dividable ? $"Show {alone!.Title} above {beside!.Title}" : "";
    private WorkspaceDockSnapshot Divide() => Dividable ? layout.Split(alone!.Id, beside!.Id) : layout;

    private void Activate(string view)
    {
        if (Current != view && Shows(view)) ShowPage(view);
    }

    private void TogglePin() => Change(layout with { Pinned = !layout.Pinned });

    private void Change(WorkspaceDockSnapshot next, bool focus = false)
    {
        if (layout != next)
        {
            var wasPinned = layout.Pinned;
            var regroup = layout.Upper.Tabs != next.Upper.Tabs || layout.Lower?.Tabs != next.Lower?.Tabs;
            layout = next;
            Render(regroup);
            Changed?.Invoke(wasPinned);
        }
        if (focus) FocusTab();
    }

    private void Render(bool regroup)
    {
        upper.SetTitle(Title(Divided ? layout.Upper.Selected : Current), !Divided || !layout.LowerActive, accent);
        lower.IsVisible = divider.IsVisible = Divided;
        if (Divided) lower.SetTitle(Title(layout.Lower!.Selected), layout.LowerActive, accent);
        groups.RowDefinitions[0].Height = new GridLength(Divided ? layout.SplitPercent : 100, GridUnitType.Star);
        groups.RowDefinitions[2].Height = Divided ? new GridLength(100 - layout.SplitPercent, GridUnitType.Star) : new GridLength(0);
        pin.Content = Pinned ? "Auto-hide" : "Pin";
        Describe(pin, Pinned ? "Auto-hide right dock" : "Pin right dock");
        Describe(split, layout.Lower is null ? SplitCaption : "Join groups");
        split.IsVisible = layout.Lower is not null || !compact && Dividable;
        if (regroup) PlaceTabs();
        foreach (var (id, (tool, tab)) in pages)
        {
            var visible = Shows(id);
            tool.View.IsVisible = tab.IsTabStop = visible;
            tab.Foreground = visible ? accent : text;
            tab.Background = visible ? selected : Brushes.Transparent;
            tab.BorderBrush = visible ? accent : Brushes.Transparent;
            tab.BorderThickness = new Thickness(0, 0, 0, 2);
        }
    }

    private void PlaceTabs()
    {
        upper.Tabs.Children.Clear();
        lower.Tabs.Children.Clear();
        foreach (var id in layout.AllTabs())
        {
            var group = Divided && layout.InLower(id) ? lower : upper;
            var (tool, tab) = pages[id];
            var page = tool.View;
            if (page.Parent != group.Body)
            {
                if (page.Parent is Grid previous) previous.Children.Remove(page);
                group.Body.Children.Add(page);
            }
            group.Tabs.Children.Add(tab);
            tab.ContextMenu = TabMenu(id);
        }
        OrderRail();
    }

    private void Navigate(string view, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key is Key.Left or Key.Right)
        {
            var tabs = !Divided ? layout.AllTabs() : layout.InLower(view) ? layout.Lower!.Tabs : layout.Upper.Tabs;
            var index = (Array.IndexOf(tabs, view) + (e.Key == Key.Right ? 1 : -1) + tabs.Length) % tabs.Length;
            ShowPage(tabs[index]);
        }
        else if (Divided && e.Key is Key.Up or Key.Down)
            ShowPage(layout.InLower(view) ? layout.Upper.Selected : layout.Lower!.Selected);
        else return;
        e.Handled = true;
        FocusTab();
    }

    private void DropTab(string tab, bool toLower, int index)
    {
        if (!ids.Contains(tab)) return;
        // The narrow header shows both rows together but does not erase the user's split.
        if (compact && layout.Lower is not null)
        {
            var boundary = layout.Upper.Tabs.Count(other => other != tab);
            toLower = index > boundary || index == boundary && layout.InLower(tab);
            if (toLower) index -= boundary;
        }
        Change(layout.Move(tab, toLower, index), focus: true);
    }

    private ContextMenu TabMenu(string tab)
    {
        var menu = new ContextMenu();
        var inLower = layout.InLower(tab);
        var tabs = inLower ? layout.Lower!.Tabs : layout.Upper.Tabs;
        var index = Array.IndexOf(tabs, tab);
        Add("Move left", index > 0, () => layout.Move(tab, inLower, index - 1));
        Add("Move right", index < tabs.Length - 1, () => layout.Move(tab, inLower, index + 1));
        Add(inLower ? "Move to upper group" : "Move to lower group", !compact,
            () => layout.Move(tab, !inLower, int.MaxValue));
        if (layout.Lower is not null) Add("Join groups", true, () => layout.SelectTab(tab).Join());
        else if (Dividable) Add(SplitCaption, !compact, Divide);
        return menu;

        void Add(string caption, bool enabled, Func<WorkspaceDockSnapshot> apply)
        {
            var item = new MenuItem { Header = caption, IsEnabled = enabled };
            item.Click += (_, _) =>
            {
                // Selection and splitter changes preserve the menu. A different tab order invalidates its indices.
                if (!ids.Contains(tab) || layout.InLower(tab) != inLower) return;
                var current = inLower ? layout.Lower!.Tabs : layout.Upper.Tabs;
                if (current.SequenceEqual(tabs)) Change(apply(), focus: true);
            };
            menu.Items.Add(item);
        }
    }

    private Control BuildRail(IBrush border)
    {
        foreach (var tool in Tools)
        {
            var id = tool.Id;
            var button = ToolButton("DockRail", tool);
            button.Click += (_, _) => RevealRequested?.Invoke(id);
            railButtons.Add(id, button);
        }
        return new Border
        {
            Name = "DockRail", IsVisible = false, HorizontalAlignment = HorizontalAlignment.Right,
            BorderBrush = border, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(2, 5),
            Width = 36, Child = new ScrollViewer
            {
                Content = railTabs, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            }
        };
    }

    private void OrderRail()
    {
        railTabs.Children.Clear();
        foreach (var tab in layout.AllTabs()) railTabs.Children.Add(railButtons[tab]);
    }

    private string Title(string view) => pages[view].Tool.Title;

    private Button ToolButton(string prefix, IDockTool tool)
    {
        var button = IconButton(prefix + tool.Name(), tool.Title, tool.Icon ?? WorkspaceIcon.Information);
        button.Tag = tool.Id;
        if (tool.Icon is null)
        {
            button.Content = tool.Title;
            button.FontWeight = FontWeight.SemiBold;
        }
        return button;
    }

    private static void Describe(Button button, string label)
    {
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
    }

    private Button IconButton(string name, string label, WorkspaceIcon icon)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Name = name;
        button.Width = 31;
        button.Height = 28;
        button.Padding = default;
        button.Content = WorkspaceStyle.Icon(icon);
        button.Foreground = text;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        Describe(button, label);
        return button;
    }

    private sealed class DockGroup : DockPanel
    {
        internal StackPanel Tabs { get; } = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        internal StackPanel Actions { get; } = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        internal Grid Body { get; } = new() { ClipToBounds = true };
        private readonly TextBlock title;
        private readonly IBrush text;

        internal DockGroup(IBrush text, IBrush border, IBrush accent)
        {
            this.text = text;
            ClipToBounds = true;
            title = WorkspaceStyle.Label("", text);
            title.FontWeight = FontWeight.SemiBold;
            title.Margin = new Thickness(4, 0, 0, 0);
            SetDock(Actions, Dock.Right);
            var line = new DockPanel { Children = { Actions, title } };
            var header = new Border
            {
                BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(4, 3, 5, 3),
                Child = new StackPanel { Children = { line, Tabs } }
            };
            PropertyChanged += (_, change) =>
            {
                if (change.Property != IsKeyboardFocusWithinProperty) return;
                var focused = IsKeyboardFocusWithin;
                header.BorderBrush = focused ? accent : border;
                header.BorderThickness = new Thickness(focused ? 3 : 0, 0, 0, 1);
                header.Padding = new Thickness(focused ? 1 : 4, 3, 5, 3);
            };
            SetDock(header, Dock.Top);
            Children.Add(header);
            Children.Add(Body);
        }

        internal void SetTitle(string label, bool active, IBrush accent)
        {
            title.Text = label;
            title.Foreground = active ? accent : text;
        }
    }
}
