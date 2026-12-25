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

internal sealed record SessionOverviewRow(OverviewTarget Target, string State, bool CanOpen, string Role, bool CanEnd,
    string? Account = null, AgentStatus? Agent = null)
{
    internal Guid Id => Target.Session.Id;
    internal string Profile => AgentPaneTitle.Compose(Target.Session.Shell, Account);
    internal int Pid => Target.Session.ProcessId;
    public override string ToString() => (Role.Length == 0 ? $"{Profile} · {Pid}" : $"{Profile} · {Pid} · {Role}") +
        (Agent is null ? "" : $" · {Agent.Text}");
}

internal sealed record OverviewNode(TerminalWindow Owner, Guid Screen, Guid? Pane, string Title, string Detail,
    bool Active, int Count, string Badge = "", Guid? ProjectId = null, bool Grouped = false, AgentStatus? Agent = null)
{
    public Guid Id => ProjectId ?? Pane ?? (Screen == Guid.Empty ? Owner.Workspace.Id : Screen);
    public int Level => ProjectId.HasValue ? -1 : Screen == Guid.Empty ? 0 : Pane is null ? 1 : 2;
}

internal sealed class SessionOverviewView : DockPanel
{
    private readonly ListBox list = new() { Name = "SessionOverviewList", SelectionMode = SelectionMode.Single, FontSize = WorkspaceStyle.FontSize, Background = Brushes.Transparent };
    private readonly TextBlock details = new() { Name = "OverviewSessionDetails", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock domains = new() { Name = "OverviewDomainSummary", TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel screens = new() { Name = "OverviewScreens" };
    private readonly IBrush primary;
    private readonly IBrush secondary;
    private readonly IBrush selection;
    private readonly TextBlock current;
    private readonly IBrush accent;
    private readonly ScrollEdgeShadows tree;
    private readonly Button switchView = ToolButton("All terminals", "OverviewHostToggle");
    private readonly StackPanel inspection;
    private IReadOnlyList<OverviewNode> renderedScreens = [];
    private bool hostMode;
    private readonly Button endBackground = ToolButton("", "OverviewEndBackground");
    private readonly Button open = ToolButton("Open terminal", "OpenOverviewSession");
    private readonly Button resources = ToolButton("Resources", "OverviewResources");
    private readonly Button settings = ToolButton("Settings", "OverviewSettings");
    private readonly Button layouts = ToolButton("Layouts", "OverviewLayouts");
    private IReadOnlyList<SessionOverviewRow> rows = [];
    private bool hostAvailable;
    private bool canOpen;
    private bool updating;
    private Guid? pendingFocusId;

    private readonly AgentStateBrushes agentBrushes;

    internal SessionOverviewView(IBrush text, IBrush muted, IBrush selected, IBrush border, IBrush highlight, IBrush alert,
        AgentStateBrushes? agents = null)
    {
        agentBrushes = agents ?? new();
        primary = text;
        secondary = muted;
        selection = selected;
        WorkspaceButtonStyle.SetIcon(open, WorkspaceIcon.Terminal);
        var catalog = ToolButton("Browse sessions", "OverviewSessions");
        catalog.Click += (_, _) => OpenTool?.Invoke("Sessions");
        var history = ToolButton("Agent history", "OverviewAgentHistory");
        history.Click += (_, _) => OpenTool?.Invoke(TerminalWindow.AgentHistoryPage);
        current = Heading("EXPLORER");
        accent = highlight;
        current.FontSize = 11;
        current.Foreground = muted;
        current.Margin = new Thickness(12, 12, 8, 8);
        tree = new ScrollEdgeShadows(new ScrollViewer { Content = screens }) { Margin = new Thickness(0, 4) };
        switchView.HorizontalAlignment = HorizontalAlignment.Stretch;
        switchView.Foreground = highlight;
        switchView.Click += (_, _) =>
        {
            hostMode = !hostMode;
            ShowMode();
            FocusList();
        };
        var addProject = ToolButton("", "OverviewNewProject");
        addProject.Content = WorkspaceStyle.Icon(WorkspaceIcon.Plus);
        addProject.Foreground = muted;
        addProject.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(addProject, "New project");
        ToolTip.SetTip(addProject, "New project…");
        addProject.Click += async (_, _) => { if (NewProject is { } create) await create(); };
        SetDock(addProject, Dock.Right);
        endBackground.Content = WorkspaceStyle.Icon(WorkspaceIcon.Stop);
        endBackground.Foreground = muted;
        endBackground.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(endBackground, "End all terminals in background…");
        ToolTip.SetTip(endBackground, "End all terminals in background…");
        endBackground.Click += async (_, _) => { if (EndBackground is { } end) await end(); };
        SetDock(endBackground, Dock.Right);
        var heading = new DockPanel { Children = { addProject, endBackground, current } };
        var nav = new StackPanel { Margin = new Thickness(0, 4) };
        foreach (var (action, icon) in new[] { (catalog, WorkspaceIcon.Sidebar), (history, WorkspaceIcon.History),
            (layouts, WorkspaceIcon.Restore),
            (resources, WorkspaceIcon.Details), (settings, WorkspaceIcon.Theme) })
        {
            var label = action.Content?.ToString() ?? "";
            AutomationProperties.SetName(action, label);
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            action.Foreground = muted;
            action.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { WorkspaceStyle.Icon(icon), new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } }
            };
            nav.Children.Add(action);
        }
        domains.Foreground = muted;
        domains.FontSize = details.FontSize = WorkspaceStyle.FontSize;
        domains.Margin = details.Margin = new Thickness(8, 3);
        var capacity = ToolButton("Host capacity", "OverviewCapacity");
        var capacityBody = new ScrollEdgeShadows(new ScrollViewer { MaxHeight = 58, Content = domains }) { IsVisible = false };
        capacity.Foreground = muted;
        capacity.HorizontalAlignment = HorizontalAlignment.Stretch;
        capacity.Click += (_, _) =>
        {
            capacityBody.IsVisible = !capacityBody.IsVisible;
            capacity.Content = capacityBody.IsVisible ? "Hide host capacity" : "Host capacity";
        };
        inspection = new StackPanel { Children = { details, open } };
        inspection.Children.Add(capacity);
        inspection.Children.Add(capacityBody);
        var footer = new StackPanel { Children = { inspection, Divider(switchView), Divider(nav) } };
        details.Foreground = muted;
        list.Foreground = open.Foreground = text;
        list.Margin = new Thickness(0);
        list.ItemTemplate = new FuncDataTemplate<SessionOverviewRow>((row, _) =>
            row is null ? new TextBlock() : OverviewTerminalRow.Build(row, text, muted, alert, agentBrushes, RunActionAsync));
        AutomationProperties.SetName(list, "Live terminals");
        AutomationProperties.SetLiveSetting(details, AutomationLiveSetting.Polite);
        SetDock(heading, Dock.Top); SetDock(footer, Dock.Bottom);
        Children.Add(heading); Children.Add(footer); Children.Add(new Grid { Children = { tree, list } });

        Border Divider(Control child) => new() { Child = child, BorderBrush = border,
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 3, 0, 0) };
        TextBlock Heading(string label) => new() { Text = label, Foreground = text, FontSize = WorkspaceStyle.FontSize,
            FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 8, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis };

        list.SelectionChanged += (_, _) => RenderSelection();
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch), new Setter(ListBoxItem.HeightProperty, 44d), new Setter(ListBoxItem.MinHeightProperty, 0d), new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 0)), new Setter(ListBoxItem.FontSizeProperty, (double)WorkspaceStyle.FontSize) }
        });
        open.Click += async (_, _) => await OpenAsync();
        list.PointerReleased += async (_, args) =>
        {
            if (args.InitialPressMouseButton == MouseButton.Left && args.Source is Visual source &&
                source.FindAncestorOfType<Button>(includeSelf: true) is null &&
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } item &&
                ReferenceEquals(item.DataContext, list.SelectedItem) && list.SelectedItem is SessionOverviewRow { CanOpen: true })
                await OpenAsync();
        };
        list.KeyDown += async (_, args) =>
        {
            if (args.Key != Key.Enter || args.Source is Visual source &&
                source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;
            args.Handled = true;
            await OpenAsync();
        };
        resources.Click += (_, _) => OpenTool?.Invoke("Resources");
        settings.Click += (_, _) => OpenTool?.Invoke("Settings");
        layouts.Click += (_, _) => OpenTool?.Invoke("Layouts");
        foreach (var button in new[] { resources, settings, layouts })
            button.Foreground = muted;
        ShowMode();
        RenderSelection();
    }

    private static Button ToolButton(string label, string? name = null)
    {
        var button = new Button { Name = name, Content = label, Height = WorkspaceStyle.RowHeight, MinHeight = 0, FontSize = WorkspaceStyle.FontSize, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 0), Background = Brushes.Transparent };
        WorkspaceStyle.Compact(button);
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        return button;
    }

    internal Func<Task>? NewProject { get; set; }
    internal Func<Task>? EndBackground { get; set; }
    internal Func<SessionOverviewRow, OverviewAction, Task>? TerminalAction { get; set; }
    internal Func<Guid, Task>? OpenSession { get; set; }
    internal Action<string>? OpenTool { get; set; }
    internal Guid? SelectedId => (list.SelectedItem as SessionOverviewRow)?.Id;

    internal void ShowAllTerminals()
    {
        hostMode = true;
        ShowMode();
    }

    internal void Update(IReadOnlyList<SessionOverviewRow> entries, bool connected, bool canOpenSession)
    {
        hostAvailable = connected; canOpen = canOpenSession;
        var focused = list.IsKeyboardFocusWithin;
        var oldSelection = SelectedId;
        if (!rows.SequenceEqual(entries))
        {
            updating = true;
            rows = entries;
            ShowMode();
            list.ItemsSource = rows;
            list.SelectedItem = rows.FirstOrDefault(row => row.Id == oldSelection);
            if (list.SelectedItem is SessionOverviewRow selected) list.ScrollIntoView(selected);
            updating = false;
            if (focused && oldSelection is Guid id && rows.Any(row => row.Id == id)) pendingFocusId = id;
        }
        RenderSelection();
    }

    private readonly Dictionary<(int Level, Guid Id), bool> branches = [];
    private readonly Dictionary<(int Level, Guid Id), Button> nodeButtons = [];

    private void ShowMode()
    {
        var hasScreens = renderedScreens.Any(n => n.Level == 1);
        list.IsVisible = inspection.IsVisible = hostMode || !hasScreens;
        tree.IsVisible = !list.IsVisible;
        // The action belongs to the "All terminals" list, so it shows under that heading only.
        endBackground.IsVisible = list.IsVisible;
        switchView.IsVisible = hasScreens;
        switchView.Content = hostMode ? "‹  Back to screens" : $"All terminals  ·  {rows.Count}";
        current.Text = list.IsVisible ? "ALL TERMINALS" : "EXPLORER";
    }

    internal void UpdateScreens(IReadOnlyList<OverviewNode> items)
    {
        if (renderedScreens.SequenceEqual(items)) return;
        var active = items.FirstOrDefault(n => n.Level == 2 && n.Active);
        var previous = renderedScreens.FirstOrDefault(n => n.Level == 2 && n.Active);
        if (active is not null && (previous?.Screen != active.Screen || previous.Pane != active.Pane))
        {
            if (!branches.GetValueOrDefault((0, active.Owner.Workspace.Id))) branches.Remove((0, active.Owner.Workspace.Id));
            if (!branches.GetValueOrDefault((1, active.Screen))) branches.Remove((1, active.Screen));
        }
        foreach (var key in branches.Keys.ToArray())
            if (!items.Any(n => n.Level == key.Level && n.Id == key.Id)) branches.Remove(key);
        renderedScreens = items;
        if (!items.Any(n => n.Level == 1)) hostMode = false;
        ShowMode();
        RenderNodes();
    }

    private void RenderNodes((int Level, Guid Id)? focus = null)
    {
        if (focus is null && tree.IsKeyboardFocusWithin)
            foreach (var (key, button) in nodeButtons)
                if (button.IsFocused) focus = key;
        screens.Children.Clear();
        nodeButtons.Clear();
        int hiddenBelow = 3;
        foreach (var node in renderedScreens)
        {
            if (node.Level == 0 && !node.Grouped && hiddenBelow == -1) hiddenBelow = 3;
            if (node.Level > hiddenBelow) continue;
            var key = (node.Level, node.Id);
            var expanded = branches.GetValueOrDefault(key, node.ProjectId.HasValue || node.Active);
            hiddenBelow = node.Level < 2 && !expanded ? node.Level : 3;
            var selected = node.Level >= 0 && node.Active && (node.Level == 2 || !expanded);
            var row = new DockPanel { Height = 26, Margin = new Thickness(5, 0, 5, 0),
                Background = selected ? selection : Brushes.Transparent };
            var indent = 3 + (node.Level + (node.ProjectId.HasValue || node.Grouped ? 1 : 0)) * 15;
            var toggle = ToolButton("");
            toggle.Content = WorkspaceStyle.Icon(expanded ? WorkspaceIcon.ChevronDown : WorkspaceIcon.ChevronRight);
            toggle.Width = 20;
            toggle.Height = 26;
            toggle.Padding = new Thickness(0);
            toggle.Foreground = node.Active ? accent : secondary;
            toggle.HorizontalContentAlignment = HorizontalAlignment.Center;
            toggle.Margin = new Thickness(indent, 0, 0, 0);
            toggle.IsTabStop = false;
            void Toggle()
            {
                branches[key] = !expanded;
                RenderNodes(key);
            }
            if (node.Level < 2)
            {
                AutomationProperties.SetName(toggle, (expanded ? "Collapse " : "Expand ") + node.Title);
                toggle.Name = $"OverviewToggle{node.Level}_{node.Id:N}";
                toggle.Click += (_, _) => Toggle();
                SetDock(toggle, Dock.Left);
                row.Children.Add(toggle);
            }
            var name = node.Level switch { -1 => "Project", 0 => "Session", 1 => "Screen", _ => "Pane" };
            var entry = ToolButton(node.Title, $"Overview{name}_{node.Id:N}");
            nodeButtons[key] = entry;
            entry.Height = 26;
            entry.Padding = new Thickness(node.Level == 2 ? indent + 20 : 0, 0, 6, 0);
            entry.HorizontalAlignment = entry.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            entry.Foreground = node.Active ? accent : secondary;
            var line = new DockPanel();
            var badge = node.Level == 2 ? node.Badge : node.Count > 1 ? node.Count.ToString() : "";
            if (badge.Length > 0)
            {
                var count = new TextBlock { Text = badge, Foreground = node.Active ? accent : secondary,
                    FontSize = 11, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                SetDock(count, Dock.Right);
                line.Children.Add(count);
            }
            if (node.Agent is { } status)
            {
                // The gap keeps the state apart from the screen count.
                var agent = new AgentStateBadge(agentBrushes) { Margin = new Thickness(4, 0, badge.Length > 0 ? 12 : 0, 0) };
                agent.Show(status);
                SetDock(agent, Dock.Right);
                line.Children.Add(agent);
            }
            var icon = WorkspaceStyle.Icon(node.Level switch
            {
                -1 => WorkspaceIcon.FolderOpen, 0 => WorkspaceIcon.Restore, 1 => WorkspaceIcon.Maximize, _ => WorkspaceIcon.Terminal
            });
            icon.Margin = new Thickness(0, 0, 6, 0);
            SetDock(icon, Dock.Left);
            line.Children.Add(icon);
            line.Children.Add(new TextBlock
            {
                Text = node.Title, Foreground = node.Active || node.Level == 0 ? primary : secondary,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = node.Active || node.Level == 0 ? FontWeight.SemiBold : FontWeight.Normal
            });
            entry.Content = line;
            var hint = $"{node.Title} · {node.Detail}" + (node.Agent is null ? "" : $" · {node.Agent.Description}");
            ToolTip.SetTip(entry, hint);
            AutomationProperties.SetName(entry, hint + (node.Active ? ", active" : ""));
            entry.Click += async (_, _) =>
            {
                if (node.ProjectId.HasValue)
                {
                    Toggle();
                    return;
                }
                if (node.Level < 2 && !expanded && node.Active)
                {
                    branches[key] = true;
                    RenderNodes(key);
                }
                await node.Owner.OpenExplorerNodeAsync(node);
            };
            entry.ContextMenu = node.Owner.CreateExplorerMenu(node);
            entry.KeyDown += async (_, e) =>
            {
                if (e.KeyModifiers != KeyModifiers.None) return;
                if (e.Key == Key.F2)
                {
                    e.Handled = true;
                    await node.Owner.RenameExplorerNodeAsync(node);
                }
                else if (node.Level < 2 && e.Key == (expanded ? Key.Left : Key.Right))
                {
                    e.Handled = true;
                    Toggle();
                }
                else if (e.Key is Key.Up or Key.Down)
                {
                    e.Handled = true;
                    var entries = nodeButtons.Values.ToList();
                    var next = entries.IndexOf(entry) + (e.Key == Key.Down ? 1 : -1);
                    if (next >= 0 && next < entries.Count) entries[next].Focus();
                }
            };
            if (node.ProjectId is Guid project)
            {
                var add = ToolButton("", $"OverviewAddProjectSession_{project:N}");
                add.Content = WorkspaceStyle.Icon(WorkspaceIcon.Plus);
                add.Foreground = secondary;
                var label = $"New session in {node.Title}";
                ToolTip.SetTip(add, label);
                AutomationProperties.SetName(add, label);
                add.Click += async (_, _) => await node.Owner.CreateProjectSessionAsync(project);
                SetDock(add, Dock.Right);
                row.Children.Add(add);
            }
            row.Children.Add(entry);
            screens.Children.Add(row);
        }
        if (!tree.IsVisible) return;
        if (focus.HasValue) (nodeButtons.GetValueOrDefault(focus.Value) ?? ActiveButton())?.Focus();
        else if (ActiveButton() is { } target)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => target.BringIntoView(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private Button? ActiveButton()
    {
        foreach (var node in renderedScreens.Reverse())
            if (node.Active && nodeButtons.TryGetValue((node.Level, node.Id), out var button)) return button;
        return nodeButtons.Values.FirstOrDefault();
    }

    internal void UpdateDomains(string summary) => domains.Text = summary;

    internal void FocusList()
    {
        if (tree.IsVisible)
        {
            ActiveButton()?.Focus();
            return;
        }
        pendingFocusId = SelectedId;
        list.Focus();
        if (list.SelectedItem is SessionOverviewRow selected) list.ScrollIntoView(selected);
    }

    private void RenderSelection()
    {
        var row = list.SelectedItem as SessionOverviewRow;
        details.Text = row is null ? hostAvailable
                ? rows.Count == 0 ? "No live terminals" : ""
                : "Session host unavailable."
            : $"{row.Profile} · PID {row.Pid}\n{row.State}";
        open.IsVisible = row is not null;
        details.IsVisible = details.Text?.Length > 0;
        open.IsEnabled = canOpen && row?.CanOpen == true;
        if (!updating && pendingFocusId is Guid id && rows.Any(item => item.Id == id) && list.IsKeyboardFocusWithin)
        {
            pendingFocusId = null;
            list.Focus();
        }
    }

    private async Task RunActionAsync(SessionOverviewRow row, OverviewAction action)
    {
        if (!canOpen || !row.CanOpen || !rows.Contains(row) || TerminalAction is not { } handler) return;
        list.SelectedItem = row;
        await handler(row, action);
    }

    private async Task OpenAsync()
    {
        if (!open.IsEnabled || list.SelectedItem is not SessionOverviewRow row || OpenSession is not { } handler)
            return;
        if (!rows.Any(item => item.Id == row.Id && item.CanOpen)) return;
        await handler(row.Id);
    }
}
