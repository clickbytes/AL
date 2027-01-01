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
    private const string AgentChoiceHint = " · right-click to choose an agent";
    private readonly TextBlock role = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock title = new()
    {
        VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0)
    };
    private readonly TextBlock zoomed = new()
    {
        Text = "Zoomed", VerticalAlignment = VerticalAlignment.Center, FontSize = WorkspaceStyle.FontSize,
        Margin = new Thickness(8, 0, 0, 0), IsVisible = false
    };
    // The split buttons, "More" and "Close pane". An inactive pane keeps their space and hides them.
    private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal };
    private readonly Button more;
    private readonly Button? take;
    private readonly Border focusMark = new()
    {
        Name = "PaneKeyboardFocus", Width = 3, Margin = new Thickness(-6, 3, 0, 3),
        HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, IsVisible = false
    };
    private readonly Border swapMark = new()
    {
        Name = "PaneSwapTarget", Height = 2, VerticalAlignment = VerticalAlignment.Bottom,
        IsHitTestVisible = false, IsVisible = false
    };
    internal BusyIndicator Activity { get; }
    internal bool IsSwapTarget { get => swapMark.IsVisible; set => swapMark.IsVisible = value; }
    private bool isActive;
    private bool observing;
    private bool writer;
    private bool showsAccount;
    private bool isZoomed;
    private readonly Button resources;
    private readonly ResourceHeaderView resourceReadings = new();
    private ResourceHeaderMode resourceMode;
    private Action<Control>? inspectResources;
    private bool canInspectResources;
    private Action<Control, IReadOnlyList<Control>>? showMenu;
    private readonly Button splitRight;
    private readonly Button splitDown;
    private readonly Button close;
    private ShortcutSelection? shortcuts;
    private string choiceHint = "";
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
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        resources = Tool(WorkspaceIcon.Resources, "Terminal resources");
        resources.Click += (_, _) => inspectResources?.Invoke(resources);
        resources.IsVisible = false;
        DockPanel.SetDock(resources, Dock.Right);
        row.Children.Add(resources);
        agent = new AgentStateBadge(agentBrushes);
        AutomationProperties.SetLiveSetting(agent, AutomationLiveSetting.Polite);
        DockPanel.SetDock(agent, Dock.Left);
        row.Children.Add(agent);
        Activity = new BusyIndicator(accent, role) { Name = "PaneActivity", MaxWidth = 188 };
        DockPanel.SetDock(Activity, Dock.Left);
        row.Children.Add(Activity);
        take = takeControl;
        if (take is not null)
        {
            take.Content = "Take control";
            WorkspaceButtonStyle.SetIcon(take, WorkspaceIcon.Control);
            WorkspaceStyle.Compact(take);
            take.Height = 20;
            take.Foreground = accent;
            take.Padding = new Thickness(6, 0);
            take.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(take, Dock.Left);
            row.Children.Add(take);
        }
        DockPanel.SetDock(zoomed, Dock.Left);
        row.Children.Add(zoomed);
        row.Children.Add(title);
        focusMark.Background = accent;
        AutomationProperties.SetName(focusMark, "Keyboard focus");
        swapMark.Background = accent;
        Child = new Grid { Children = { row, focusMark, swapMark } };
        splitRight = Tool(WorkspaceIcon.SplitRight, "Split right");
        splitDown = Tool(WorkspaceIcon.SplitDown, "Split down");
        more = Tool(WorkspaceIcon.More, "More");
        more.Click += (_, _) => ShowActions();
        close = Tool(WorkspaceIcon.Close, "Close pane");
        actions.Children.AddRange([tools, more]);
        SizeChanged += (_, _) => ArrangeActions();
        Reveal();
    }

    // The selected pane stays highlighted when focus moves to the dock, a tool or a dialog.
    internal void TrackKeyboardFocus(TerminalView terminal)
    {
        terminal.GotFocus += (_, _) => focusMark.IsVisible = true;
        terminal.LostFocus += (_, _) => focusMark.IsVisible = false;
    }

    internal bool IsZoomed
    {
        get => isZoomed;
        set
        {
            if (isZoomed == value) return;
            isZoomed = value;
            ArrangeActions();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsKeyboardFocusWithinProperty) Reveal();
    }

    // Opacity, not visibility: the title does not move and Tab still reaches the buttons.
    private void Reveal()
    {
        var shown = isActive || IsPointerOver || IsKeyboardFocusWithin;
        actions.Opacity = shown ? 1 : 0;
        actions.IsHitTestVisible = shown;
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

    /// <param name="fillSplits">Adds the choices of what to start in one direction. Null when there is no choice.</param>
    internal void BindTools(Func<WorkspaceAxis, Task> split, Action<ItemCollection, WorkspaceAxis>? fillSplits,
        Func<Task> closePane)
    {
        tools.Children.AddRange([splitRight, splitDown]);
        actions.Children.Add(close);
        splitRight.Click += async (_, _) => await split(WorkspaceAxis.Horizontal);
        splitDown.Click += async (_, _) => await split(WorkspaceAxis.Vertical);
        if (fillSplits is not null)
        {
            choiceHint = AgentChoiceHint;
            OfferSplits(splitRight, WorkspaceAxis.Horizontal);
            OfferSplits(splitDown, WorkspaceAxis.Vertical);
        }
        close.Click += async (_, _) => await closePane();
        ShowTips();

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
        }
    }

    internal void ShowShortcuts(ShortcutSelection selection)
    {
        shortcuts = selection;
        ShowTips();
    }

    private void ShowTips()
    {
        Tip(splitRight, WorkspaceActionIds.PaneSplitRight, choiceHint + FocusHint("right"));
        Tip(splitDown, WorkspaceActionIds.PaneSplitDown, choiceHint + FocusHint("down"));
        Tip(close, WorkspaceActionIds.PaneClose);

        string FocusHint(string direction) => shortcuts?.Text($"{WorkspaceActionIds.PaneFocus}:{direction}") is { Length: > 0 } key
            ? $"\nFocus pane {direction} · {key}" : "";

        void Tip(Button button, string action, string suffix = "")
        {
            var chord = shortcuts?.Text(action) ?? "";
            ToolTip.SetTip(button, AutomationProperties.GetName(button) + (chord.Length == 0 ? "" : $" · {chord}") + suffix);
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

    /// <param name="show">Opens the pane menu under a control, with these entries first.</param>
    internal void BindMenu(Action<Control, IReadOnlyList<Control>> show) => showMenu = show;

    // The pane menu, plus what the header has no room for.
    private void ShowActions()
    {
        var extras = new List<Control>();
        if (canInspectResources && !resources.IsVisible && inspectResources is { } inspect)
        {
            var item = new MenuItem { Header = "Terminal resources" };
            item.Click += (_, _) => inspect(more);
            extras.Add(item);
        }
        if (isActive && take is not null && observing && !take.IsVisible)
        {
            var item = new MenuItem { Header = "Take control", IsEnabled = take.IsEnabled };
            item.Click += (_, _) =>
            {
                if (isActive && take.IsEnabled && observing)
                    take.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            };
            extras.Add(item);
        }
        showMenu?.Invoke(more, extras);
    }

    internal bool IsAction(Visual source) =>
        source == actions || actions.IsVisualAncestorOf(source) ||
        source == resources || resources.IsVisualAncestorOf(source) ||
        take is not null && (source == take || take.IsVisualAncestorOf(source));

    internal void SetTheme(TerminalTheme theme)
    {
        var background = Color.Parse(theme.Surface);
        surface.Color = background;
        text.Color = Color.Parse(theme.Text);
        muted.Color = Color.Parse(theme.Muted);
        zoomed.Foreground = muted;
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
        var offersResources = inspectResources is not null && canInspectResources;
        var marks = (observing ? PaneHeaderMarks.ReadOnly : writer ? PaneHeaderMarks.None : PaneHeaderMarks.Status) |
            (isZoomed ? PaneHeaderMarks.Zoomed : PaneHeaderMarks.None);
        var layout = PaneHeaderLayout.Arrange(Bounds.Width, showsAccount, marks, agentStatus is not null,
            offersResources ? resourceMode : ResourceHeaderMode.Off);
        agent.Show(agentStatus, layout.AgentText);
        role.IsVisible = !writer;
        role.Margin = new Thickness(agentStatus is null ? 0 : 8, 0, 0, 0);
        zoomed.IsVisible = isZoomed;
        if (take is not null) take.IsVisible = isActive && layout.TakeControl;
        tools.IsVisible = layout.Splits;
        resources.IsVisible = layout.Values;
        resourceReadings.SetDisplay(layout.Values, layout.Charts);
        if (layout.Values)
        {
            if (resources.Content != resourceReadings) resources.Content = resourceReadings;
            resources.Width = layout.Charts ? ResourceHeaderView.ChartsWidth : ResourceHeaderView.ValuesWidth;
        }
        Reveal();
    }

    internal static string? PendingRole(SessionController owner) => owner.Reconnecting ? "Reconnecting…" :
        owner.PendingInputOperation switch
        {
            SessionController.InputOperation.Connecting => "Connecting…",
            SessionController.InputOperation.Attaching => "Attaching…",
            SessionController.InputOperation.CheckingControl => "Checking control…",
            SessionController.InputOperation.TakingControl => "Taking control…",
            _ => null
        };

    internal void Update(SessionController owner, bool active, string? placeholder = null, bool restoreOwnerChanged = false,
        string? endedRole = null)
    {
        var current = owner.Current;
        var ownerChanged = current is null && restoreOwnerChanged;
        isActive = active;
        canInspectResources = current is { Exited: false };
        var operation = PendingRole(owner);
        writer = operation is null && current is { CanWrite: true, Exited: false } && owner.CanWrite;
        observing = current is { CanWrite: false, Exited: false };
        showsAccount = current is not null && AgentAccounts.Shared.LabelFor(current.Id) is not null;
        agentStatus = current is { Exited: false } ? AgentStates.Shared.Find(current.Id) : null;
        Background = active ? strip : surface;
        title.Foreground = active ? text : muted;
        role.Foreground = owner.CanWrite ? accent : warning;
        role.Text = operation ?? current switch
        {
            { Exited: true } => "Exited",
            { CanWrite: true } => owner.CanWrite ? "In control" : "Syncing…",
            not null => "Read-only",
            _ when ownerChanged => WorkspaceStyle.RestoreOwnerChangedLabel,
            _ when endedRole is not null => endedRole,
            _ => placeholder is null ? "Disconnected" : "Saved layout"
        };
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
