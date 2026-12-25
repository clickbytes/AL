using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly StackPanel sessionTabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly Border screenRow = new() { Name = "ScreenRow", IsVisible = false };
    private int publishedScreens = -1;
    private bool screenTabsHidden;
    private readonly Dictionary<Guid, (Button Button, TextBlock Title, TextBlock Count, AgentStateBadge Agent)> screenTabLabels = [];

    private readonly Dictionary<Guid, TabCpuIndicator> sessionIndicators = [];
    private readonly Dictionary<Guid, TabCpuIndicator> screenIndicators = [];

    private void BuildScreenRow()
    {
        screenRow.Background = ThemeBackground;
        screenRow.BorderBrush = ThemeBorder;
        screenRow.BorderThickness = new Thickness(0, 0, 0, 1);
        screenRow.Height = 26;
        var navigation = new ScrollViewer
        {
            Name = "ScreenNavigation",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = strip
        };
        screenRow.Child = navigation;
        Opened += (_, _) => { RefreshSessionTabs(); StartTabCpuSampling(); };
        Closed += (_, _) => RefreshSessionTabs();
    }

    private void RefreshScreenRow()
    {
        screenRow.IsVisible = tabs.Views.Count > 1 && !screenTabsHidden;
        if (publishedScreens == tabs.Views.Count) return;
        publishedScreens = tabs.Views.Count;
        if (IsVisible) RefreshSessionTabs();
    }

    private void RenderScreenTabs()
    {
        strip.Children.Clear();
        screenTabLabels.Clear();
        screenIndicators.Clear();
        foreach (var tab in tabs.Views)
        {
            if (!tab.IsRestored && !controller.Sessions.Any(item => item.Id == tab.SessionId)) continue;
            bool active = !tools.IsVisible && displayedTab == tab.ViewId;
            var title = Label("", WorkspaceStyle.FontSize, active ? Text : Muted,
                active ? FontWeight.SemiBold : FontWeight.Normal);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var count = Label("", 11, active ? Accent : Muted);
            count.Margin = new Thickness(7, 0, 0, 0);
            DockPanel.SetDock(count, Dock.Right);
            var button = ActionButton("", WorkspaceButtonVariant.Ghost);
            WorkspaceStyle.Compact(button);
            button.Name = tab.IsRestored ? $"WorkspaceScreen_{tab.ViewId:N}" : $"WorkspaceTab_{tab.SessionId:N}";
            button.Background = Brushes.Transparent;
            button.Height = 23;
            button.MaxWidth = 205;
            button.Padding = new Thickness(12, 0, 10, 0);
            var agent = new AgentStateBadge(agentBrushes) { Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(agent, Dock.Left);
            button.Content = new DockPanel { Children = { count, agent, title } };
            button.Click += async (_, _) => await SelectViewAsync(tab.ViewId);
            button.ContextMenu = ScreenTabMenu(tab.ViewId);
            screenTabLabels.Add(tab.ViewId, (button, title, count, agent));
            if (!active)
            {
                strip.Children.Add(WrapScreenIndicator(tab.ViewId, button, button));
                continue;
            }

            var close = ActionButton("", WorkspaceButtonVariant.Ghost);
            WorkspaceStyle.Compact(close);
            close.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
            ToolTip.SetTip(close, "Close screen");
            AutomationProperties.SetName(close, "Close screen");
            close.Click += async (_, _) => await CloseScreenAsync(tab.ViewId);
            close.Background = Brushes.Transparent;
            close.Foreground = Text;
            close.Padding = new Thickness(0);
            close.MinHeight = close.MinWidth = 0;
            close.Height = 23;
            close.Width = 22;
            var selected = new Border
            {
                Background = Surface, BorderBrush = Accent, BorderThickness = new Thickness(0, 2, 0, 0),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { button, close } }
            };
            strip.Children.Add(WrapScreenIndicator(tab.ViewId, selected, button));
            Dispatcher.UIThread.Post(() => selected.BringIntoView(), DispatcherPriority.Loaded);
        }
        UpdateScreenTabLabels();
    }

    private void UpdateScreenTabLabels()
    {
        // Every theme change ends here, also a preview, and the terminal already has that theme.
        agentBrushes.Apply(new ThemeColors(terminal.ColorTheme));
        for (var index = 0; index < tabs.Views.Count; index++)
        {
            var tab = tabs.Views[index];
            if (!screenTabLabels.TryGetValue(tab.ViewId, out var labels)) continue;
            var layout = layouts.GetValueOrDefault(tab.ViewId);
            var first = layout?.Panes.FirstOrDefault();
            SessionInfo? session = tab.IsRestored && first is not null
                ? panes.GetValueOrDefault(first.PaneId)?.Controller.Current
                : controller.Sessions.FirstOrDefault(item => item.Id == tab.SessionId);
            var profile = session?.Shell ?? (first is not null ? restoredPaneBindings.GetValueOrDefault(first.PaneId)?.ProfileId : null);
            var name = ScreenTitle(tab.ViewId, index);
            labels.Title.Text = WorkspaceMarkerCaption.Format(name, snapshotMap.MarkerId(tab.ViewId),
                committedTheme.Name == "Contrast");
            var count = layout?.Panes.Count ?? 1;
            labels.Count.Text = count > 1 ? $"×{count}" : "";
            labels.Count.IsVisible = count > 1;
            var detail = session is null ? "" : session.Exited ? " · Exited" : $" · PID {session.ProcessId}";
            var hint = $"{name} · {count} {(count == 1 ? "pane" : "panes")}" +
                (profile is null ? "" : $" · {AgentPaneTitle.For(session?.Id, profile)}") + detail;
            var status = AgentStates.Shared.Urgent(ScreenTerminals(tab));
            labels.Agent.Show(status);
            screenIndicators[tab.ViewId].Describe(status is null ? hint : $"{hint} · {status.Description}");
        }
    }

    private ContextMenu ScreenTabMenu(Guid id)
    {
        var menu = new ContextMenu { Items = { RenameItem("Rename screen…", () => RenameNodeAsync(id, null)) } };
        AddCloseScreen(menu, id);
        AddEndTerminal(menu, id);
        return menu;
    }

    private void AddCloseScreen(ContextMenu menu, Guid screen)
    {
        var close = new MenuItem { Header = "Close screen" };
        close.Click += async (_, _) => await CloseScreenAsync(screen);
        var background = new MenuItem { Header = "Move to background" };
        background.Click += async (_, _) => await MoveToBackgroundAsync(screen);
        menu.Items.Add(close);
        menu.Items.Add(background);
    }

    private void AddEndTerminal(ContextMenu menu, Guid screen, Guid? pane = null)
    {
        var end = new MenuItem { Header = "End terminal…", IsEnabled = false };
        Func<bool>? stillSelected = null;
        bool Available() => !tools.IsVisible && displayedTab == screen && (pane is null || ActiveViewId == pane) &&
            ActionBlocker(AL.Commands.CapabilityRegistry.EndSession, ActiveViewId) is null;
        menu.Opening += (_, _) =>
        {
            stillSelected = CapturePaletteTarget(ActiveViewId);
            end.IsEnabled = Available();
        };
        end.Click += async (_, _) =>
        {
            if (stillSelected?.Invoke() == true && Available())
                await RunWorkspaceActionAsync(AL.Commands.CapabilityRegistry.EndSession, ActiveViewId);
        };
        menu.Items.Add(end);
    }

    private TerminalWindow[] OpenSessionWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Where(w => w.IsVisible && !w.closing).ToArray()
            : closing ? [] : [this];

    private void RenameOpenSession(Guid id, string name)
    {
        foreach (var window in OpenSessionWindows().Where(w => w.Workspace.Id == id))
            window.Workspace.DisplayName = name;
        RefreshSessionTabs();
    }

    private void RefreshSessionTabs()
    {
        var windows = OpenSessionWindows();
        foreach (var window in windows)
        {
            window.RenderSessionTabs(windows);
            window.UpdateScreenOverview();
        }
    }

    private void RenderSessionTabs(TerminalWindow[] windows)
    {
        sessionTabs.Children.Clear();
        sessionIndicators.Clear();
        sessionAgentBadges.Clear();
        var sessions = windows.Select(w => new SessionWindowInfo(w.Workspace, w.tabs.Views.Count,
            w == this || !w.restoringMainSnapshot && w.tabs.Views.Count > 0)).ToArray();
        foreach (var (id, current, count, title) in SessionTabsPresenter.Group(sessions, Workspace.Id))
        {
            var marker = windows.First(w => w.Workspace.Id == id).Workspace.SessionMarkerId;
            var caption = Label(WorkspaceMarkerCaption.Format(title, marker, committedTheme.Name == "Contrast"), WorkspaceStyle.FontSize, current ? Text : Muted,
                current ? FontWeight.SemiBold : FontWeight.Normal);
            caption.MaxWidth = 160;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            var agent = new AgentStateBadge(agentBrushes);
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { agent, caption } };
            if (count > 0) content.Children.Add(Label($"{count} {(count == 1 ? "screen" : "screens")}", 11, current ? Accent : Muted));
            var button = ActionButton("", WorkspaceButtonVariant.Ghost);
            WorkspaceStyle.Compact(button);
            button.Name = $"FullSessionTab_{id:N}";
            button.Content = content;
            button.Padding = new Thickness(10, 0);
            button.Height = 31;
            button.Background = current ? ActiveSessionBackground() : Brushes.Transparent;
            button.BorderBrush = current ? Accent : Brushes.Transparent;
            button.BorderThickness = new Thickness(0, 2, 0, 0);
            var hint = $"{title} · {count} {(count == 1 ? "screen" : "screens")}";
            AutomationProperties.SetName(button, hint);
            ToolTip.SetTip(button, hint);
            button.Click += (_, _) => FocusOpenSession(id);
            if (current) button.ContextMenu = SessionTabMenu();
            var meter = new TabCpuIndicator(button, button) { Caption = hint };
            if (currentAppearance is { } appearance) meter.ApplyAppearance(appearance);
            sessionIndicators.Add(id, meter);
            sessionTabs.Children.Add(meter);
            sessionAgentBadges.Add(id, (agent, meter, hint));
            ShowSessionAgent(id, windows);
            if (current) Dispatcher.UIThread.Post(() => button.BringIntoView(), DispatcherPriority.Loaded);
        }
    }

    private IBrush ActiveSessionBackground() =>
        currentAppearance is { ReducedEffects: false } ? new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(ThemeSelected.Color, 0), new GradientStop(Surface.Color, 1)]
        } : ThemeSelected;

    private ContextMenu SessionTabMenu()
    {
        var browse = new MenuItem { Header = "Browse sessions" };
        browse.Click += async (_, _) => await OpenSessionCatalogAsync();
        var create = new MenuItem { Header = "New session…" };
        create.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewSession);
        var budgets = new MenuItem { Header = "Projects & budgets…" };
        budgets.Click += async (_, _) => await OpenBudgetsAsync();
        var menu = new ContextMenu { Items = { RenameItem("Rename session…", RenameSessionAsync), RecoveryMenuItem(), budgets, browse, create } };
        menu.Opening += (_, _) => create.IsEnabled = CanCreateWorkspace;
        if (tabs.Views.Count == 1)
        {
            var id = tabs.Views[0].ViewId;
            AddCloseScreen(menu, id);
            AddEndTerminal(menu, id);
        }
        return menu;
    }

    private void FocusOpenSession(Guid id)
    {
        var target = id == Workspace.Id ? this : FindOpenWorkspace(id, history: false);
        if (target is null || target.closing || target.restoringMainSnapshot) return;
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        target.tools.ReturnToTerminal();
        target.Activate();
        target.RestoreWorkspaceFocus();
    }
}
