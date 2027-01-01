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
    private readonly Dictionary<WorkspaceDockView, (Button Tab, Control Page)> pages = [];
    private readonly Grid groups = new() { RowDefinitions = new("*,Auto,*"), Margin = new Thickness(5, 0, 0, 0) };
    private readonly DockGroup upper, lower;
    private readonly DockGrip divider;
    private readonly Button pin, split;
    private readonly IBrush text, accent, selected;
    private bool compact;
    private WorkspaceDockSnapshot layout = DockLayout.Default();
    private bool Divided => layout.Lower is not null && !compact;
    private double AvailableHeight => Math.Max(1, groups.Bounds.Height - divider.Height);
    internal bool Pinned => layout.Pinned;
    internal bool MenuOpen => pages.Values.Any(p => p.Tab.ContextMenu?.IsOpen == true);
    internal WorkspaceDockView Current => layout.View;
    internal bool Shows(WorkspaceDockView view) => Current == view || Divided &&
        (layout.Upper.Selected == view || layout.Lower!.Selected == view);
    internal event Action<bool>? Changed;
    internal event Action<double>? WidthRequested;
    internal event Action? Dismissed;
    internal event Action<WorkspaceDockView>? RevealRequested;
    internal Control Rail { get; }
    private readonly StackPanel railTabs = new() { Spacing = 3 };

    internal WorkspaceToolDock(IReadOnlyDictionary<WorkspaceDockView, Control> views, IBrush foreground,
        IBrush highlight, IBrush selection, IBrush border)
    {
        (text, accent, selected) = (foreground, highlight, selection);
        upper = new DockGroup(text, border, accent);
        lower = new DockGroup(text, border, accent);
        var close = IconButton("DockClose", "Close right dock", WorkspaceIcon.Close);
        close.Click += (_, _) => Dismissed?.Invoke();
        split = IconButton("DockSplit", "Show AL above Problems", WorkspaceIcon.SplitDown);
        split.Click += (_, _) => Change(layout.Lower is null ? layout.Split() : layout.Join(), focus: true);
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
        foreach (var (kind, page) in views)
        {
            var tab = ToolButton("Dock", kind);
            tab.Tag = kind;
            tab.Click += (_, _) => ShowPage(kind);
            tab.GotFocus += (_, _) => Activate(kind);
            tab.KeyDown += (_, e) => Navigate(kind, e);
            page.GotFocus += (_, _) => Activate(kind);
            page.AddHandler(PointerPressedEvent, (_, _) => Activate(kind), RoutingStrategies.Tunnel);
            pages.Add(kind, (tab, page));
        }
        _ = new DockTabDrag(this, upper.Tabs, lower.Tabs, accent, DropTab);
        Render(regroup: true);
    }

    internal void FocusTab() => pages[Current].Tab.Focus();
    internal void ShowPage(WorkspaceDockView page) => Change(layout.SelectTab(page));
    internal WorkspaceDockSnapshot Capture(int width, bool visible) => layout with { Width = width, Visible = visible };

    internal void Restore(WorkspaceDockSnapshot snapshot)
    {
        layout = snapshot;
        Render(regroup: true);
    }

    internal void SetCompact(bool value)
    {
        if (compact == value) return;
        compact = value;
        Render(regroup: true);
    }

    private void Activate(WorkspaceDockView view)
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
        upper.SetTitle(Label(Divided ? layout.Upper.Selected : Current), !Divided || !layout.LowerActive, accent);
        lower.IsVisible = divider.IsVisible = Divided;
        if (Divided) lower.SetTitle(Label(layout.Lower!.Selected), layout.LowerActive, accent);
        groups.RowDefinitions[0].Height = new GridLength(Divided ? layout.SplitPercent : 100, GridUnitType.Star);
        groups.RowDefinitions[2].Height = Divided ? new GridLength(100 - layout.SplitPercent, GridUnitType.Star) : new GridLength(0);
        pin.Content = Pinned ? "Auto-hide" : "Pin";
        Describe(pin, Pinned ? "Auto-hide right dock" : "Pin right dock");
        Describe(split, layout.Lower is null ? "Show AL above Problems" : "Join groups");
        split.IsVisible = !compact || layout.Lower is not null;
        if (regroup) PlaceTabs();
        foreach (var (kind, (tab, page)) in pages)
        {
            var visible = Shows(kind);
            page.IsVisible = tab.IsTabStop = visible;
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
        foreach (var kind in layout.AllTabs())
        {
            var group = Divided && layout.InLower(kind) ? lower : upper;
            var (tab, page) = pages[kind];
            if (page.Parent != group.Body)
            {
                if (page.Parent is Grid previous) previous.Children.Remove(page);
                group.Body.Children.Add(page);
            }
            group.Tabs.Children.Add(tab);
            tab.ContextMenu = TabMenu(kind);
        }
        OrderRail();
    }

    private void Navigate(WorkspaceDockView kind, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key is Key.Left or Key.Right)
        {
            var tabs = !Divided ? layout.AllTabs() : layout.InLower(kind) ? layout.Lower!.Tabs : layout.Upper.Tabs;
            var index = (Array.IndexOf(tabs, kind) + (e.Key == Key.Right ? 1 : -1) + tabs.Length) % tabs.Length;
            ShowPage(tabs[index]);
        }
        else if (Divided && e.Key is Key.Up or Key.Down)
            ShowPage(layout.InLower(kind) ? layout.Upper.Selected : layout.Lower!.Selected);
        else return;
        e.Handled = true;
        FocusTab();
    }

    private void DropTab(WorkspaceDockView tab, bool toLower, int index)
    {
        // The narrow header shows both rows together but does not erase the user's split.
        if (compact && layout.Lower is not null)
        {
            var boundary = layout.Upper.Tabs.Count(other => other != tab);
            toLower = index > boundary || index == boundary && layout.InLower(tab);
            if (toLower) index -= boundary;
        }
        Change(layout.Move(tab, toLower, index), focus: true);
    }

    private ContextMenu TabMenu(WorkspaceDockView tab)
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
        else Add("Show AL above Problems", !compact, () => layout.Split());
        return menu;

        void Add(string caption, bool enabled, Func<WorkspaceDockSnapshot> apply)
        {
            var item = new MenuItem { Header = caption, IsEnabled = enabled };
            item.Click += (_, _) => Change(apply(), focus: true);
            menu.Items.Add(item);
        }
    }

    private Control BuildRail(IBrush border)
    {
        foreach (var kind in Enum.GetValues<WorkspaceDockView>())
        {
            var button = ToolButton("DockRail", kind);
            button.Tag = kind;
            button.Click += (_, _) => RevealRequested?.Invoke(kind);
            railTabs.Children.Add(button);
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
        var buttons = railTabs.Children.ToDictionary(button => (WorkspaceDockView)button.Tag!);
        railTabs.Children.Clear();
        foreach (var tab in layout.AllTabs()) railTabs.Children.Add(buttons[tab]);
    }

    internal static string Label(WorkspaceDockView view) => view == WorkspaceDockView.Assistant ? "AL" : view.ToString();

    private Button ToolButton(string prefix, WorkspaceDockView view)
    {
        var button = IconButton(prefix + view, Label(view), view switch
        {
            WorkspaceDockView.Files => WorkspaceIcon.FolderOpen,
            WorkspaceDockView.Problems => WorkspaceIcon.Failure,
            WorkspaceDockView.Sessions => WorkspaceIcon.Sessions,
            WorkspaceDockView.Watch => WorkspaceIcon.Eye,
            _ => WorkspaceIcon.Information
        });
        if (view == WorkspaceDockView.Assistant)
        {
            button.Content = Label(view);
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
