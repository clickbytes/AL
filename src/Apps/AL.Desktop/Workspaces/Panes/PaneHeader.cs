using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class PaneHeader : Border
{
    private readonly TextBlock role = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock title = new()
    {
        VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0)
    };
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal };
    private readonly Button more;
    private readonly Button? take;
    private bool isActive;
    private bool observing;
    private bool writer;
    private bool showsAccount;
    private readonly Button find;
    private readonly Button resources;
    private readonly ResourceHeaderView resourceReadings = new();
    private readonly Control resourceIcon = WorkspaceStyle.Icon(WorkspaceIcon.Resources);
    private ResourceHeaderMode resourceMode;
    private Action<Control>? inspectResources;
    private bool canInspectResources;
    private Action<ItemCollection, WorkspaceAxis>? offerSplits;
    private readonly Button move;
    private readonly Button splitRight;
    private readonly Button splitDown;
    private readonly Button detach;
    private readonly SolidColorBrush surface = new();
    private readonly SolidColorBrush strip = new();
    private readonly SolidColorBrush text = new();
    private readonly SolidColorBrush muted = new();
    private readonly SolidColorBrush accent = new();
    private readonly SolidColorBrush warning = new();
    private readonly AgentStateBrushes agentBrushes = new();
    private readonly AgentStateBadge agent;
    private AgentStatus? agentStatus;
    private (Guid? Id, string? Shell, int? Pid, string? Detail, string? Alias, bool OwnerChanged) displayed;
    internal string? DisplayName { get; set; }

    internal PaneHeader(Button? takeControl = null)
    {
        Height = WorkspaceStyle.BarHeight;
        Padding = new Thickness(8, 0, 2, 1);
        BorderThickness = new Thickness(0, 0, 0, 1);
        ClipToBounds = true;
        role.FontSize = title.FontSize = WorkspaceStyle.FontSize;
        AutomationProperties.SetLiveSetting(role, AutomationLiveSetting.Polite);
        var row = new DockPanel();
        DockPanel.SetDock(tools, Dock.Right);
        row.Children.Add(tools);
        resources = Tool(WorkspaceIcon.Resources, "Terminal resources");
        resources.Width = WorkspaceStyle.RowHeight;
        resources.Click += (_, _) => inspectResources?.Invoke(resources);
        resources.IsVisible = false;
        DockPanel.SetDock(resources, Dock.Right);
        row.Children.Add(resources);
        more = Tool(WorkspaceIcon.ChevronDown, "Pane actions");
        more.Click += (_, _) => ShowActions();
        DockPanel.SetDock(more, Dock.Right);
        row.Children.Add(more);
        take = takeControl;
        if (take is not null)
        {
            take.Content = "Take control";
            WorkspaceButtonStyle.SetIcon(take, WorkspaceIcon.Control);
            WorkspaceStyle.Compact(take);
            take.Height = 20;
            take.Foreground = accent;
            take.Padding = new Thickness(6, 0);
            DockPanel.SetDock(take, Dock.Right);
            row.Children.Add(take);
        }
        DockPanel.SetDock(role, Dock.Left);
        row.Children.Add(role);
        agent = new AgentStateBadge(agentBrushes);
        AutomationProperties.SetLiveSetting(agent, AutomationLiveSetting.Polite);
        DockPanel.SetDock(agent, Dock.Left);
        row.Children.Add(agent);
        row.Children.Add(title);
        Child = row;
        find = Tool(WorkspaceIcon.Search, "Find in this terminal");
        splitRight = Tool(WorkspaceIcon.SplitRight, "Split right");
        splitDown = Tool(WorkspaceIcon.SplitDown, "Split down");
        move = Tool(WorkspaceIcon.Move, "Move to a new window");
        detach = Tool(WorkspaceIcon.Detach, "Detach pane and keep the terminal running");
        SizeChanged += (_, _) => ArrangeActions();
    }

    private Button Tool(WorkspaceIcon icon, string label)
    {
        var button = new Button { Content = WorkspaceStyle.Icon(icon) };
        WorkspaceStyle.Compact(button);
        button.Width = 22;
        button.Height = WorkspaceStyle.RowHeight;
        button.Padding = new Thickness(0);
        button.Foreground = muted;
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }

    /// <param name="fillSplits">Adds the choices of what to start in one direction.</param>
    internal void BindTools(Action search, Func<WorkspaceAxis, Task> split,
        Action<ItemCollection, WorkspaceAxis> fillSplits, Func<Task> transfer, Func<Task> close)
    {
        offerSplits = fillSplits;
        tools.Children.AddRange([find, splitRight, splitDown, move, detach]);
        find.Click += (_, _) => search();
        splitRight.Click += async (_, _) => await split(WorkspaceAxis.Horizontal);
        splitDown.Click += async (_, _) => await split(WorkspaceAxis.Vertical);
        OfferSplits(splitRight, WorkspaceAxis.Horizontal);
        OfferSplits(splitDown, WorkspaceAxis.Vertical);
        move.Click += async (_, _) => await transfer();
        detach.Click += async (_, _) => await close();

        void OfferSplits(Button button, WorkspaceAxis axis)
        {
            // Right mouse button, Shift+F10 or the Menu key. The accounts are read each time.
            button.ContextRequested += (_, request) =>
            {
                request.Handled = true;
                var menu = new ChromedMenuFlyout();
                fillSplits(menu.Items, axis);
                FlyoutBase.SetAttachedFlyout(button, menu);
                menu.ShowAt(button);
            };
            ToolTip.SetTip(button, AutomationProperties.GetName(button) + " · right-click to choose an agent");
        }
    }

    internal Control ResourcesAnchor => resources.IsVisible ? resources : more;

    internal void UpdateResources(ResourceHeaderMode mode, IReadOnlyList<TerminalResourceSample> history) =>
        UpdateResources(mode, history, System.Diagnostics.Stopwatch.GetTimestamp());

    internal void UpdateResources(ResourceHeaderMode mode, IReadOnlyList<TerminalResourceSample> history, long now)
    {
        if (resourceMode != mode)
        {
            resourceMode = mode;
            ArrangeActions();
        }
        resourceReadings.Update(history, now);
    }

    internal void BindResources(Action<Control> inspect)
    {
        inspectResources = inspect;
        ArrangeActions();
    }

    private void ShowActions()
    {
        var menu = new ChromedMenuFlyout();
        if (canInspectResources && !resources.IsVisible && inspectResources is { } inspect)
        {
            var item = new MenuItem { Header = "Terminal resources" };
            item.Click += (_, _) =>
            {
                menu.Hide();
                inspect(more);
            };
            menu.Items.Add(item);
        }
        if (isActive)
        {
            if (take is not null && observing && !take.IsVisible) Add(take, "Take control");
            foreach (var button in tools.Children.OfType<Button>().Where(b => b.IsVisible))
                Add(button, AutomationProperties.GetName(button) ?? "Pane action");
            // A narrow header has no buttons to right-click.
            if (offerSplits is { } offer)
                foreach (var axis in Enum.GetValues<WorkspaceAxis>())
                {
                    var item = new MenuItem { Header = AgentSplitMenu.Direction(axis) + " with…" };
                    offer(item.Items, axis);
                    menu.Items.Add(item);
                }
        }
        if (menu.Items.Count > 0) menu.ShowAt(more);

        void Add(Button action, string label)
        {
            var item = new MenuItem { Header = label, IsEnabled = action.IsEnabled };
            item.Click += (_, _) =>
            {
                if (isActive && action.IsEnabled && (action != take || observing))
                    action.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            };
            menu.Items.Add(item);
        }
    }

    internal bool IsAction(Visual source) =>
        source == more || more.IsVisualAncestorOf(source) || source == tools || tools.IsVisualAncestorOf(source) ||
        source == resources || resources.IsVisualAncestorOf(source) ||
        take is not null && (source == take || take.IsVisualAncestorOf(source));

    internal void SetTheme(TerminalTheme theme)
    {
        var background = Color.Parse(theme.Surface);
        surface.Color = background;
        text.Color = Color.Parse(theme.Text);
        muted.Color = Color.Parse(theme.Muted);
        accent.Color = Color.Parse(theme.Accent);
        warning.Color = new ThemeColors(theme).Warning;
        resourceReadings.SetTheme(theme);
        agentBrushes.Apply(new ThemeColors(theme));
        BorderBrush = Brush.Parse(theme.Border);
        strip.Color = Color.FromRgb(Blend(background.R, text.Color.R), Blend(background.G, text.Color.G),
            Blend(background.B, text.Color.B));
        Background = isActive ? strip : surface;
        static byte Blend(byte a, byte b) => (byte)Math.Round(a * 0.92 + b * 0.08);
    }

    private void ArrangeActions()
    {
        var width = Bounds.Width;
        var offersResources = inspectResources is not null && canInspectResources;
        // Knowing which account is typed into matters more than the readings.
        var titleAndMenuWidth = showsAccount ? 260 : 128;
        const double observerControlsWidth = 90;
        const double toolsWidth = 122;
        var available = width - titleAndMenuWidth - (observing ? observerControlsWidth : 0);
        // A narrow header keeps the icon of the agent state and drops its text.
        const double stateTextWidth = 155;
        const double stateIconWidth = 24;
        var stateText = available >= stateTextWidth;
        agent.Show(agentStatus, stateText);
        agent.Margin = new Thickness(writer ? 0 : 8, 0, 0, 0);
        if (agentStatus is not null) available -= stateText ? stateTextWidth : stateIconWidth;
        resources.IsVisible = offersResources && width >= 180;
        var preferredWidth = !offersResources || resourceMode == ResourceHeaderMode.Off ? WorkspaceStyle.RowHeight
            : resourceMode == ResourceHeaderMode.ValuesAndCharts ? ResourceHeaderView.ChartsWidth : ResourceHeaderView.ValuesWidth;
        var showReadings = resources.IsVisible && resourceMode != ResourceHeaderMode.Off &&
            available >= ResourceHeaderView.ValuesWidth;
        var showCharts = showReadings && resourceMode == ResourceHeaderMode.ValuesAndCharts &&
            available >= ResourceHeaderView.ChartsWidth;
        resourceReadings.SetDisplay(showReadings, showCharts);
        var resourceContent = showReadings ? (Control)resourceReadings : resourceIcon;
        if (resources.Content != resourceContent) resources.Content = resourceContent;
        resources.Width = showCharts ? ResourceHeaderView.ChartsWidth
            : showReadings ? ResourceHeaderView.ValuesWidth : WorkspaceStyle.RowHeight;
        tools.IsVisible = isActive && available >= toolsWidth + preferredWidth;
        more.IsVisible = offersResources && !resources.IsVisible ||
            isActive && !tools.IsVisible && (tools.Children.Count > 0 || observing && take is not null);
        role.IsVisible = !writer;
        if (take is not null) take.IsVisible = observing && isActive && width >= 255;
    }

    internal void Update(SessionController owner, bool active, string? placeholder = null, bool restoreOwnerChanged = false,
        bool connectionEnded = false)
    {
        var current = owner.Current;
        var ownerChanged = current is null && restoreOwnerChanged;
        isActive = active;
        canInspectResources = current is { Exited: false };
        writer = current is { CanWrite: true, Exited: false } && owner.CanWrite;
        observing = current is { CanWrite: false, Exited: false };
        showsAccount = current is not null && AgentAccounts.Shared.LabelFor(current.Id) is not null;
        agentStatus = current is { Exited: false } ? AgentStates.Shared.Find(current.Id) : null;
        Background = active ? strip : surface;
        title.Foreground = active ? text : muted;
        role.Foreground = owner.CanWrite ? accent : warning;
        role.Text = current switch
        {
            { Exited: true } => "Exited",
            { CanWrite: true } => owner.CanWrite ? "In control" : "Synchronizing…",
            not null => "Observer",
            _ when ownerChanged => WorkspaceStyle.RestoreOwnerChangedLabel,
            _ when connectionEnded => "Connection ended",
            _ => placeholder is null ? "Disconnected" : "Saved layout"
        };
        find.IsVisible = move.IsVisible = current is { Exited: false };
        if (take is not null)
        {
            take.IsEnabled = observing && !owner.Busy;
        }
        ArrangeActions();
        var detail = current is null ? placeholder ?? owner.Message : null;
        // A name set by the window already holds the account. Without one, the header adds it here.
        var label = DisplayName ?? (current is null ? null : AgentPaneTitle.For(current.Id, current.Shell));
        var identity = (current?.Id, current?.Shell, current?.ProcessId, detail, label, ownerChanged);
        if (displayed == identity) return;
        displayed = identity;
        title.Text = label ?? detail;
        var recoveryTip = ownerChanged ? WorkspaceStyle.RestoreOwnerChangedDetail : null;
        ToolTip.SetTip(role, recoveryTip);
        var full = current is null ? null : $"{title.Text} · PID {current.ProcessId}";
        ToolTip.SetTip(title, full ?? recoveryTip ?? owner.Message);
        // The visible title can be trimmed. The accessible name keeps all of it.
        AutomationProperties.SetName(title, full ?? title.Text ?? "");
    }
}
