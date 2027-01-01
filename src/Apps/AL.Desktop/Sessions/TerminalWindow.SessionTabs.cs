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
    private ScreenRow screenRow = null!;
    private int publishedScreens = -1;
    private readonly Dictionary<Guid, (Button Button, TextBlock Title, TextBlock Count, AgentStateBadge Agent)> screenTabLabels = [];

    private TabCpuMonitor Cpu => parts.Terminals.Cpu;
    private TabCpuSampler tabCpu => Cpu.Samples;
    private Dictionary<Guid, TabCpuIndicator> sessionIndicators => Cpu.Sessions;
    private Dictionary<Guid, TabCpuIndicator> screenIndicators => Cpu.Screens;
    private ReachedLimitNotices? reachedLimits;
    private readonly AgentStateBrushes agentBrushes = new();

    private void HearBells() => parts.Terminals.Bells.Hear(controller.Sessions, settings.Current.Bell);

    private void ConfigureAgentStates()
    {
        WaitingAgents.ShowWaitingAgents();
        controller.ProgramsReported = programs => Services.AgentStates.Report(controller, programs);
        Opened += (_, _) =>
        {
            parts.Terminals.AgentTabs.Start(WaitingAgents.ShowWaitingAgents);
            Services.Attention.Start();
        };
        Activated += (_, _) => Services.Attention.Evaluate();
        Closed += (_, _) => parts.Terminals.AgentTabs.Dispose();
    }

    private (TabCpuTarget? Key, SessionController? Owner) ScreenCpuTarget(Guid? id, Guid? pane) =>
        TabCpuMonitor.Target(paneState, id, pane);

    private TabCpuIndicator WrapScreenIndicator(Guid id, Control content, Button button)
    {
        var meter = new TabCpuIndicator(content, button);
        if (currentAppearance is { } appearance) meter.ApplyAppearance(appearance);
        screenIndicators.Add(id, meter);
        return meter;
    }

    private void ObserveLimits(TabCpuTarget target, SessionInfo session, TerminalResourceSnapshot snapshot)
    {
        // The window that holds a terminal tells about it. Other windows only show its usage.
        if (ResourceHolder(target.Session) is not null)
            (reachedLimits ??= new(this, id => OpenResourcesAtAsync(id))).Observe(target,
                $"{AccountTitle(session)} · PID {session.ProcessId}", snapshot);
    }

    private void BuildScreenRow()
    {
        screenRow = new ScreenRow(strip, ThemeBackground, ThemeBorder, Muted, Accent);
        screenRow.NewScreen += async () => await RunCommandAsync(WorkspaceActionIds.NewScreen);
        screenRow.Options += ShowNewTabOptions;
        _ = new TabReorder(strip, Accent, MoveScreenTab);
        HintShortcut(screenRow.NewScreenButton, ScreenRow.NewScreenName, WorkspaceActionIds.NewScreen);
        Opened += (_, _) =>
        {
            RefreshSessionTabs();
            Cpu.Start(new(() => new(IsActive, IsVisible, tools.IsVisible, tools.Current == "Resources"),
                ObserveLimits, () => { UpdateInspectorSummary(); UpdateResourcesPage(); RefreshFooterMetrics(); }));
        };
        Closed += (_, _) => { Cpu.Dispose(); RefreshSessionTabs(); };
    }

    private void PublishScreenCount()
    {
        if (publishedScreens == tabs.Views.Count) return;
        publishedScreens = tabs.Views.Count;
        if (IsVisible) RefreshSessionTabs();
    }

    private void RenderScreenTabs()
    {
        strip.Children.Clear();
        Control? shown = null;
        screenTabLabels.Clear();
        screenIndicators.Clear();
        foreach (var tab in tabs.Views)
        {
            bool active = !tools.IsVisible && displayedTab == tab.ViewId;
            var title = Label("", WorkspaceStyle.FontSize, active ? Text : Muted,
                active ? FontWeight.SemiBold : FontWeight.Normal);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var count = Label("", 11, active ? Accent : Muted);
            count.Margin = new Thickness(7, 0, 0, 0);
            DockPanel.SetDock(count, Dock.Right);
            var button = ActionButton("", WorkspaceButtonVariant.Ghost);
            WorkspaceStyle.Compact(button);
            button.Name = $"WorkspaceScreen_{tab.ViewId:N}";
            button.Background = Brushes.Transparent;
            button.Height = 23;
            button.MaxWidth = 205;
            button.Padding = new Thickness(12, 0, 10, 0);
            var agent = new AgentStateBadge(agentBrushes) { Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(agent, Dock.Left);
            button.Content = new DockPanel { Children = { count, agent, title } };
            button.Click += async (_, _) => await SelectViewAsync(tab.ViewId);
            screenTabLabels.Add(tab.ViewId, (button, title, count, agent));
            var close = TabCloseButton("CloseScreen", "Close screen", 23);
            var row = TabHabits.Attach(button, close, active, () => CloseScreenAsync(tab.ViewId),
                () => RenameNodeAsync(tab.ViewId, null), ScreenTabMenu(tab.ViewId));
            Control content = row;
            if (active)
                content = new Border
                {
                    Name = "ActiveScreenTab", Background = Surface, BorderBrush = Accent,
                    BorderThickness = new Thickness(0, 2, 0, 0), Child = row
                };
            var meter = WrapScreenIndicator(tab.ViewId, content, button);
            meter.Tag = tab.ViewId;
            strip.Children.Add(meter);
            if (active) shown = content;
        }
        screenRow.KeepInView(shown);
        UpdateScreenTabLabels();
    }

    private void UpdateScreenTabLabels()
    {
        // Every theme change ends here, also a preview, and the terminal already has that theme.
        agentBrushes.Apply(new ThemeColors(shownTheme));
        for (var index = 0; index < tabs.Views.Count; index++)
        {
            var tab = tabs.Views[index];
            if (!screenTabLabels.TryGetValue(tab.ViewId, out var labels)) continue;
            var layout = layouts.GetValueOrDefault(tab.ViewId);
            var first = layout?.Panes.FirstOrDefault();
            var session = first is null ? null : panes.GetValueOrDefault(first.PaneId)?.Controller.Current;
            var profile = session?.Shell ?? (first is not null ? restoredPaneBindings.GetValueOrDefault(first.PaneId)?.ProfileId : null);
            var name = ScreenTitle(tab.ViewId, index);
            var rang = parts.Terminals.Bells.IsMarked(tab.ViewId);
            labels.Title.Text = (rang ? "● " : "") + WorkspaceMarkerCaption.Format(name, snapshotMap.MarkerId(tab.ViewId),
                committedTheme.Name == "Contrast");
            var count = layout?.Panes.Count ?? 1;
            labels.Count.Text = count > 1 ? $"×{count}" : "";
            labels.Count.IsVisible = count > 1;
            var detail = session is null ? "" : session.Exited ? " · Exited" : $" · PID {session.ProcessId}";
            var hint = $"{name} · {count} {(count == 1 ? "pane" : "panes")}" +
                (profile is null ? "" : $" · {Services.Titles.For(session?.Id, profile)}") + detail;
            var status = Services.AgentStates.Urgent(paneState.SessionsOf(tab));
            labels.Agent.Show(status);
            screenIndicators[tab.ViewId].Describe(status is null ? hint : $"{hint} · {status.Description}");
        }
    }

    private Button TabCloseButton(string name, string label, double height)
    {
        var close = ActionButton("", WorkspaceButtonVariant.Ghost);
        WorkspaceStyle.Compact(close);
        close.Name = name;
        close.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
        ToolTip.SetTip(close, label);
        AutomationProperties.SetName(close, label);
        close.Background = Brushes.Transparent;
        close.Foreground = Text;
        close.Padding = new Thickness(0);
        close.MinHeight = close.MinWidth = 0;
        close.Height = height;
        close.Width = 22;
        return close;
    }

    private ContextMenu ScreenTabMenu(Guid id)
    {
        int Index() => tabs.Views.TakeWhile(tab => tab.ViewId != id).Count();
        var left = RenameItem("Move left", () =>
        {
            MoveScreenTab(id, Index() - 1);
            return Task.CompletedTask;
        });
        var right = RenameItem("Move right", () =>
        {
            MoveScreenTab(id, Index() + 1);
            return Task.CompletedTask;
        });
        var window = RenameItem("Move to new window", () => MoveScreenToNewWindowAsync(id));
        var reopen = RenameItem("Reopen closed screen", ReopenClosedScreenAsync);
        var menu = new ContextMenu { Items = { RenameItem("Rename screen…", () => RenameNodeAsync(id, null)), left, right, window } };
        AddCloseScreen(menu, id);
        menu.Items.Add(reopen);
        menu.Opening += (_, _) =>
        {
            var index = Index();
            left.IsEnabled = index > 0;
            right.IsEnabled = index < tabs.Views.Count - 1;
            window.IsEnabled = tabs.Views.Count > 1 && controller.Connected;
            reopen.IsEnabled = ReopenBlocker is null;
        };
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

    private void MoveScreenTab(Guid screen, int index)
    {
        if (closing || Phases.IsReceivingScreens || !tabs.Move(screen, index)) return;
        navigation.Invalidate();
        Refresh();
        RenderScreenTabs();
        MarkMainSnapshotDirty();
    }

    // Only the screen that shows can move, so it is selected first.
    private async Task MoveScreenToNewWindowAsync(Guid screen)
    {
        if (displayedTab != screen) await SelectViewAsync(screen);
        await MoveScreenAsync(screen, null);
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
        IOpenWindow[] open = [.. windows.Select(window => window.Seen)];
        foreach (var window in windows)
        {
            window.RenderSessionTabs(open);
            window.UpdateScreenOverview();
            window.RefreshHomeIfShown();
        }
    }

    private void RenderSessionTabs(IOpenWindow[] windows)
    {
        sessionTabs.Children.Clear();
        Control? shown = null;
        sessionIndicators.Clear();
        parts.Terminals.AgentTabs.Clear();
        // The tabs of a window are the sessions that it can show. Other windows have tabs of their own.
        var held = FrameMembers.Where(w => w == this || w.IsVisible && !w.closing).ToArray();
        var sessions = held.Select(w => new SessionWindowInfo(w.Workspace, w.tabs.Views.Count,
            w == this || !w.Phases.IsRestoringLayout && w.tabs.Views.Count > 0)).ToArray();
        foreach (var (id, current, count, title) in SessionTabsPresenter.Group(sessions, Workspace.Id))
        {
            var marker = held.First(w => w.Workspace.Id == id).Workspace.SessionMarkerId;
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
            var close = TabCloseButton("CloseSession", "Close session", 31);
            var row = TabHabits.Attach(button, close, current, () =>
            {
                CloseSession(id);
                return Task.CompletedTask;
            }, () => InSessionAsync(id, window => window.RenameSessionAsync()), SessionTabMenu(id));
            var meter = new TabCpuIndicator(row, button) { Caption = hint };
            if (currentAppearance is { } appearance) meter.ApplyAppearance(appearance);
            sessionIndicators.Add(id, meter);
            sessionTabs.Children.Add(meter);
            parts.Terminals.AgentTabs.Add(id, agent, meter, hint, windows);
            if (current) shown = meter;
        }
        sessionScrolling.Keep(shown);
    }

    private IBrush ActiveSessionBackground() =>
        currentAppearance is { ReducedEffects: false } ? new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(ThemeSelected.Color, 0), new GradientStop(Surface.Color, 1)]
        } : ThemeSelected;

    private ContextMenu SessionTabMenu() => SessionTabMenu(Workspace.Id);

    // The menu of a tab acts on the window of its session.
    private ContextMenu SessionTabMenu(Guid id)
    {
        MenuItem Command(string label, Func<TerminalWindow, Task> run) =>
            RenameItem(label, () => InSessionAsync(id, run));
        var create = Command("New session…", window => window.RunCommandAsync(WorkspaceActionIds.NewSession));
        var close = RenameItem("Close session", () =>
        {
            CloseSession(id);
            return Task.CompletedTask;
        });
        var window = RenameItem("Move to new window", () =>
        {
            InFrame(id)?.MoveToOwnFrame();
            return Task.CompletedTask;
        });
        var menu = new ContextMenu
        {
            Items =
            {
                Command("Rename session…", window => window.RenameSessionAsync()),
                Command("After a restart…", window => window.OpenSessionRecoveryAsync()),
                Command("Projects & budgets…", window => window.OpenBudgetsAsync()),
                Command("Open session…", window => window.OpenSessionCatalogAsync()),
                create, window, close
            }
        };
        menu.Opening += (_, _) =>
        {
            create.IsEnabled = CanCreateWorkspace;
            window.IsEnabled = InFrame(id)?.place.CanLeave == true;
        };
        if (id == Workspace.Id && tabs.Views.Count == 1) AddCloseScreen(menu, tabs.Views[0].ViewId);
        return menu;
    }

    private TerminalWindow? InFrame(Guid session) =>
        FrameMembers.FirstOrDefault(window => window.Workspace.Id == session && !window.closing);

    private Task InSessionAsync(Guid id, Func<TerminalWindow, Task> run) =>
        FocusOpenSession(id) is { } window ? run(window) : Task.CompletedTask;

    // Its terminals keep running, and the session can be opened again.
    private void CloseSession(Guid id)
    {
        Window[] windows = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.Where(window => window is IWorkspaceWindow owned && owned.Workspace.Id == id).ToArray()
            : id == Workspace.Id ? [this] : [];
        foreach (var window in windows) window.Close();
    }

    private TerminalWindow? FocusOpenSession(Guid id)
    {
        var target = id == Workspace.Id ? this : FindOpenWorkspace(id);
        if (target is null || target.closing || target.Phases.IsRestoringLayout) return null;
        target.tools.ReturnToTerminal();
        target.BringForward();
        target.RestoreWorkspaceFocus();
        return target;
    }
}
