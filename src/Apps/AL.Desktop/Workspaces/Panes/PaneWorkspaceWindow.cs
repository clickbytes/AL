using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class PaneWorkspaceWindow : AlWindow, IWorkspaceWindow
{
    private readonly SessionController directory = new();
    private readonly Dictionary<Guid, WorkspacePaneView> panes = new();
    private readonly ComboBox sessions = new() { MinWidth = 160 };
    private readonly WrapPanel tools = new() { Margin = new Thickness(8) };
    private readonly WorkspaceLayoutView layoutView;
    private readonly ThemeSelection themeSelection = new();
    private readonly PaneWindowBrushes brushes = new();
    private TerminalTheme theme => themeSelection.Committed;
    private ResolvedAppearance appearance;
    private int defaultFontSize;
    private DesktopPreferences inputPreferences;
    internal TerminalTheme DialogTheme => theme;
    private string? defaultShell;
    private string? domain;
    private WorkspaceLayout layout;
    private bool operating;
    private bool closing;
    private bool shutdown;

    private sealed record SessionChoice(Guid Id, string Label, int Pid)
    {
        public override string ToString() => $"{Label} · {Pid}";
    }

    public WorkspaceContext Workspace { get; }
    bool IWorkspaceWindow.IsChangingLayout => !snapshotsReady;
    bool IWorkspaceWindow.IsClosing => closing;

    /// <param name="ownTheme">A theme of this window, or null to follow Settings.</param>
    public PaneWorkspaceWindow(Guid? sessionId, TerminalTheme? ownTheme, string? defaultShell = null, string? domain = null,
        WorkspaceContext? workspace = null)
    {
        Workspace = workspace ?? WorkspaceContext.Create();
        var savedPreferences = new SettingsPresenter(DesktopPreferencesStore.Open).Load();
        themeSelection.Follow(TerminalTheme.All.Single(item => item.Name == savedPreferences.Theme));
        themeSelection.Commit(ownTheme);
        inputPreferences = savedPreferences;
        appearance = DesktopFontCatalog.Installed.Resolve(theme, savedPreferences);
        defaultFontSize = savedPreferences.TerminalFontSize ?? TerminalMetrics.DefaultFontSize;
        FontFamily = new FontFamily(appearance.UiFamily);
        this.domain = domain;
        this.defaultShell = defaultShell;
        PaintWindow();
        Title = "AL’s Terminal · Pane workspace";
        Width = 1040;
        Height = 680;
        MinWidth = 760;
        MinHeight = 440;
        var first = new WorkspacePane(Guid.NewGuid(), sessionId);
        if (!WorkspaceLayout.TryRestore(first, first.PaneId, out var initial))
            throw new ArgumentException("Expected a valid session ID.", nameof(sessionId));
        layout = initial;
        layoutView = new WorkspaceLayoutView(CreatePane, ResizeSplit);
        tools.Children.Add(sessions);
        AddButton("Split right", WorkspaceIcon.SplitRight, () => SplitSelectedAsync(WorkspaceAxis.Horizontal));
        AddButton("Split down", WorkspaceIcon.SplitDown, () => SplitSelectedAsync(WorkspaceAxis.Vertical));
        AddButton("New shell + split", WorkspaceIcon.Plus, () => CreateAndSplitAsync());
        AddButton("Swap next", WorkspaceIcon.ChevronRight, () => ChangeOrderAsync(move: false));
        AddButton("Move left", WorkspaceIcon.ArrowLeft, () => ChangeOrderAsync(move: true));
        AddButton("Close pane", WorkspaceIcon.Close, ClosePaneAsync);
        AddButton("Move to background", WorkspaceIcon.Background, MoveToBackgroundAsync);
        AddButton("Resources", WorkspaceIcon.Resources, async () =>
        {
            Notify(await ResourceInspector.ShowAsync(this, panes[layout.ActivePaneId].Controller,
                Brush.Parse(theme.Surface), Brush.Parse(theme.Text)), NoticeSeverity.Information);
        });
        ConfigureSnapshots();
        DockPanel.SetDock(tools, Dock.Top);
        var statusBar = BuildStatusBar();
        DockPanel.SetDock(statusBar, Dock.Bottom);
        var body = new DockPanel { Children = { tools, statusBar, layoutView } };
        Content = new AlDialogHost(this, WithTitleBar(body, brushes.Surface, brushes.Text, brushes.Muted,
            brushes.Border));
        ((AlDialogHost)Content).ApplyAppearance(appearance);

        AddHandler(KeyDownEvent, HandleShortcut, RoutingStrategies.Tunnel);
        Closing += FinishClosing;
        directory.Changed += RefreshChoices;
        directory.Changed += RefreshStatusBar;
        directory.Reported += ReportFromTerminal;
        directory.ProfilesReported = AgentSessionProfiles.Shared.Replace;
        directory.ProgramsReported = programs => AgentStates.Shared.Report(directory, programs);
        Opened += (_, _) =>
        {
            AgentAccounts.Shared.Changed += RefreshAccounts;
            _ = AgentAccounts.Shared.ReloadAsync();
            AgentStates.Shared.Changed += RefreshPaneHeaders;
            AgentAttentionMonitor.Shared.Start();
            PreferenceBroadcast.Shared.Saved -= ApplyPreferences;
            PreferenceBroadcast.Shared.Saved += ApplyPreferences;
        };
        Activated += (_, _) => AgentAttentionMonitor.Shared.Evaluate();
        Closed += (_, _) =>
        {
            AgentAccounts.Shared.Changed -= RefreshAccounts;
            AgentStates.Shared.Changed -= RefreshPaneHeaders;
            PreferenceBroadcast.Shared.Saved -= ApplyPreferences;
        };
        Opened += async (_, _) => await RunAsync(OpenWorkspaceAsync);
    }

    private void AddButton(string label, WorkspaceIcon icon, Func<Task> command)
    {
        var button = WorkspaceButtonStyle.CreateThemed(label, WorkspaceButtonVariant.Secondary, theme);
        WorkspaceButtonStyle.SetIcon(button, icon);
        button.Margin = new Thickness(2);
        button.Click += async (_, _) => await RunAsync(command);
        tools.Children.Add(button);
    }

    private Control CreatePane(WorkspacePane pane)
    {
        var control = new WorkspacePaneView(pane, Activate, theme)
        {
            ExpectedGeneration = restoredStates.GetValueOrDefault(pane.PaneId) == WorkspaceRestoreStatus.AttachAvailable
                ? savedPanes.GetValueOrDefault(pane.PaneId)?.Session?.OwnerGeneration : null
        };
        control.SetFontFamily(appearance.TerminalFamily);
        control.SetFontSize(defaultFontSize, isOverride: false);
        var shortcuts = ShortcutSelection.From(inputPreferences);
        control.Terminal.SetInputPreferences(shortcuts, inputPreferences.CtrlWheelZoom);
        control.Header.ShowShortcuts(shortcuts);
        control.TextSizeActionHandler = action =>
        {
            control.ApplyTextSizeAction(action, defaultFontSize);
            MarkSnapshotDirty();
        };
        if (savedPanes.TryGetValue(pane.PaneId, out var saved))
        {
            if (saved.FontSizeDip is int size) control.SetFontSize(size, isOverride: true);
            if (pane.SessionId is null)
                control.SetPlaceholder(saved.ProfileId, restoredStates.GetValueOrDefault(pane.PaneId));
        }
        panes.Add(pane.PaneId, control);
        CreatePaneMenu(new OwnPane(this, pane.PaneId, control)).Attach(control.Header, control);
        control.Controller.Reported += ReportFromTerminal;
        control.Controller.TerminalEnded += ended =>
        {
            // The controller forgets the session right after this event.
            var message = AgentEndText.For(control.Controller.Current, agent: true, DateTime.UtcNow, PaneAgentStart.Ended);
            Dispatcher.UIThread.Post(() => _ = UiCommand.RunAsync(async () =>
            {
                // The close that ended this terminal removes the pane itself.
                await panesClosing.Finished(pane.PaneId);
                if (closing || panes.GetValueOrDefault(pane.PaneId) != control ||
                    control.Controller.Current is { } current && current.Id != ended) return;
                if (await EmptyAgentPaneAsync(pane.PaneId, ended, message)) return;
                if (layout.Panes.Count == 1)
                {
                    // As after a close: the saved session does not bring the dead pane back.
                    emptied = true;
                    snapshotDirty = true;
                    Close();
                }
                else await RemovePaneViewAsync(pane.PaneId, "Terminal exited.");
            }, "Close exited terminal"));
        };
        return control;
    }

    // This window has no search, agents, zoom, screens or names, so its menu leaves those entries out.
    private PaneMenu CreatePaneMenu(IPaneHandle pane) => new(pane, new PaneMenuCommands
    {
        PaneCount = _ => layout.Panes.Count,
        HostReady = () => directory.Connected,
        Split = axis => RunAsync(() => CreateAndSplitAsync(axis)),
        Shortcut = action => ShortcutSelection.From(inputPreferences).Gesture(action)
    });

    private sealed class OwnPane(PaneWorkspaceWindow window, Guid paneId, WorkspacePaneView view) : IPaneHandle
    {
        public Guid PaneId => paneId;
        public SessionController Controller => view.Controller;
        public TerminalView Terminal => view.Terminal;
        public bool MovesToScreens => false;

        public bool Activate()
        {
            if (window.closing || window.operating || window.panes.GetValueOrDefault(paneId) != view) return false;
            window.Activate(paneId);
            view.FocusTerminal();
            return window.layout.ActivePaneId == paneId;
        }

        public Task MoveAsync(PaneDestination destination) => Task.CompletedTask;
        public Task CloseAsync() => window.RunAsync(window.ClosePaneAsync);
        public Task MoveToBackgroundAsync() => window.RunAsync(window.MoveToBackgroundAsync);
        public Task EndAsync() => Task.CompletedTask;
    }

    private void PaintWindow()
    {
        var colors = new ThemeColors(theme);
        brushes.Apply(theme, colors);
        Background = Brush.Parse(theme.Background);
        ApplyWorkspaceTheme(theme, colors);
        foreach (var button in tools.Children.OfType<Button>())
            WorkspaceButtonStyle.ApplyTheme(button, WorkspaceButtonVariant.Secondary, colors,
                Color.Parse(theme.Border), colors.Danger);
    }

    private void ApplyPreferences(DesktopPreferences preferences)
    {
        if (closing) return;
        defaultShell = preferences.Shell;
        domain = preferences.Domain;
        RefreshInputPreferences(preferences);
        themeSelection.Follow(TerminalTheme.All.Single(item => item.Name == preferences.Theme));
        PaintWindow();
        if (Content is AlDialogHost dialogs) dialogs.ApplyTheme(theme);
        foreach (var pane in panes.Values) pane.SetTheme(theme);
        appearance = DesktopFontCatalog.Installed.Resolve(theme, preferences);
        defaultFontSize = preferences.TerminalFontSize ?? TerminalMetrics.DefaultFontSize;
        FontFamily = new FontFamily(appearance.UiFamily);
        if (Content is AlDialogHost host) host.ApplyAppearance(appearance);
        foreach (var pane in panes.Values)
        {
            pane.SetFontFamily(appearance.TerminalFamily);
            pane.SetFontSize(defaultFontSize, isOverride: false);
        }
    }

    private void RefreshInputPreferences(DesktopPreferences preferences)
    {
        inputPreferences = preferences;
        var shortcuts = ShortcutSelection.From(preferences);
        foreach (var pane in panes.Values)
        {
            pane.Terminal.SetInputPreferences(shortcuts, preferences.CtrlWheelZoom);
            pane.Header.ShowShortcuts(shortcuts);
        }
    }

    private void RefreshLayout()
    {
        layoutView.ShowLayout(layout);
        foreach (var (id, pane) in panes) pane.SetActive(id == layout.ActivePaneId);
        MarkSnapshotDirty();
    }

    private void RefreshAccounts()
    {
        if (closing) return;
        RefreshChoices();
        RefreshPaneHeaders();
    }

    private void RefreshPaneHeaders()
    {
        if (closing) return;
        foreach (var pane in panes.Values) pane.RefreshHeader();
    }

    private void RefreshChoices()
    {
        var previous = sessions.ItemsSource as SessionChoice[];
        var selected = (sessions.SelectedItem as SessionChoice)?.Id;
        var choices = directory.Sessions.Select(s => new SessionChoice(s.Id,
            AgentAccounts.Shared.LabelFor(s.Id) is { } account ? AgentPaneTitle.Compose(s.Shell, account) : s.Shell,
            s.ProcessId)).ToArray();
        if (previous?.SequenceEqual(choices) == true) return;
        sessions.ItemsSource = choices;
        sessions.SelectedItem = choices.FirstOrDefault(c => c.Id == selected) ?? choices.FirstOrDefault();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (operating || closing) return;
        operating = true;
        tools.IsEnabled = false;
        try { await action(); }
        catch (Exception failure) { Notify(failure.Message, NoticeSeverity.Failure); }
        finally
        {
            operating = false;
            tools.IsEnabled = !closing;
            if (closing) Close();
        }
    }

    private Task SplitSelectedAsync(WorkspaceAxis axis) =>
        sessions.SelectedItem is SessionChoice selected ? SplitAsync(selected.Id, axis, layout.ActivePaneId) : Task.CompletedTask;

    private async Task CreateAndSplitAsync(WorkspaceAxis? direction = null)
    {
        if (layout.Panes.Count >= WorkspaceLayout.MaximumPanes)
        {
            Notify("Four panes are already open.", NoticeSeverity.Warning);
            return;
        }
        var shell = defaultShell ?? WorkspaceTabs.Preferred(directory.Shells);
        if (!directory.Connected || shell is null || !ShellSelection.CanStart(shell, directory.Shells))
        {
            Notify(shell is null || !directory.Connected ? "No shell is available." : ShellSelection.Missing(shell),
                NoticeSeverity.Warning);
            return;
        }
        var anchor = layout.ActivePaneId;
        var axis = direction ?? (layout.Panes.Count == 1 ? WorkspaceAxis.Horizontal : WorkspaceAxis.Vertical);
        if (await Shells.StartAsync(directory, new(shell, Domain: domain), (80, 24), stillWanted: () => !closing)
            is not { } created)
        {
            Notify(directory.Message, NoticeSeverity.Warning);
            return;
        }
        await directory.DetachAsync();
        await SplitAsync(created.Id, axis, anchor);
    }

    private async Task SplitAsync(Guid session, WorkspaceAxis axis, Guid anchor)
    {
        var pane = new WorkspacePane(Guid.NewGuid(), session);
        if (!layout.TrySplit(anchor, pane, Guid.NewGuid(), axis, 50, out var next))
        {
            Notify("This workspace already has four panes.", NoticeSeverity.Warning);
            return;
        }
        layout = next;
        RefreshLayout();
        var added = panes[pane.PaneId];
        await added.ConnectAsync();
        Activate(pane.PaneId);
        added.FocusTerminal();
        Notify("Use Take control when this pane should write.", NoticeSeverity.Information);
    }

    private async Task RemovePaneViewAsync(Guid id, string? message)
    {
        if (!layout.TryClose(id, out var next)) return;
        layout = next;
        var retired = panes[id];
        panes.Remove(id);
        savedPanes.Remove(id);
        restoredStates.Remove(id);
        RefreshLayout();
        await retired.DisposeAsync();
        if (closing) return;
        panes[layout.ActivePaneId].FocusTerminal();
        if (message is not null) Notify(message, NoticeSeverity.Information);
    }

    private void ResizeSplit(Guid id, int ratio)
    {
        if (layout.TryResize(id, ratio, out var next))
        {
            layout = next;
            RefreshLayout();
        }
    }

    private void Activate(Guid pane)
    {
        if (layout.TryActivate(pane, out var next) && !ReferenceEquals(layout, next))
        {
            layout = next;
            RefreshLayout();
        }
    }

    private Task ChangeOrderAsync(bool move)
    {
        var target = layout.Panes.SkipWhile(p => p.PaneId != layout.ActivePaneId).Skip(1).FirstOrDefault() ??
            layout.Panes[0];
        var changed = move
            ? layout.TryMove(layout.ActivePaneId, target.PaneId, Guid.NewGuid(), WorkspaceAxis.Horizontal,
                50, true, out var next)
            : layout.TrySwap(layout.ActivePaneId, target.PaneId, out next);
        if (changed)
        {
            layout = next;
            RefreshLayout();
        }
        return Task.CompletedTask;
    }

    // Of the shortcuts, this window has those of its panes.
    private void HandleShortcut(object? sender, KeyEventArgs e)
    {
        if (AlDialogHost.For(this).IsOpen) return;
        var shortcuts = ShortcutSelection.From(inputPreferences);
        if (shortcuts.Matches(WorkspaceActionIds.PaneClose, e.Key, e.KeyModifiers))
        {
            e.Handled = true;
            _ = RunAsync(ClosePaneAsync);
            return;
        }
        if (!WorkspaceShortcuts.TryPaneAction(shortcuts, e.Key, e.KeyModifiers, KeyboardLayout.TypesWithAltGr,
            out var action)) return;
        switch (action.Id)
        {
            case WorkspaceActionIds.AgentNextWaiting:
                GoToWaitingAgent();
                break;
            case WorkspaceActionIds.PaneSplitRight:
                _ = RunAsync(() => CreateAndSplitAsync(WorkspaceAxis.Horizontal));
                break;
            case WorkspaceActionIds.PaneSplitDown:
                _ = RunAsync(() => CreateAndSplitAsync(WorkspaceAxis.Vertical));
                break;
            case WorkspaceActionIds.PaneFocus or WorkspaceActionIds.PaneResize
                when Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction):
                if (action.Id == WorkspaceActionIds.PaneFocus)
                {
                    if (layout.DirectionalNeighbor(layout.ActivePaneId, direction) is not { } next) return;
                    Activate(next.PaneId);
                    panes[next.PaneId].FocusTerminal();
                }
                else
                {
                    if (!layout.TryResizeToward(layout.ActivePaneId, direction, WorkspaceLayout.ResizeStep, out var resized)) return;
                    layout = resized;
                    RefreshLayout();
                }
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void FinishClosing(object? sender, WindowClosingEventArgs e)
    {
        if (AskBeforeClosing(e.CloseReason)) e.Cancel = true;
        else _ = UiCommand.RunAsync(() => FinishClosingAsync(e), "Close pane workspace");
    }

    private async Task FinishClosingAsync(WindowClosingEventArgs e)
    {
        if (shutdown) return;
        e.Cancel = true;
        closing = true;
        AlDialogHost.For(this).Cancel();
        snapshotTimer.Stop();
        tools.IsEnabled = false;
        if (operating) return;
        operating = true;
        directory.Changed -= RefreshChoices;
        directory.Changed -= RefreshStatusBar;
        try
        {
            try { await SaveLastAsync(mayWait: e.CloseReason != WindowCloseReason.OSShutdown); }
            catch (Exception failure) { System.Diagnostics.Trace.TraceWarning("Workspace save failed: {0}", failure.Message); }
            await Task.WhenAll(panes.Values.Select(pane => pane.DisposeAsync().AsTask()).Append(directory.DisposeAsync().AsTask()));
        }
        finally
        {
            shutdown = true;
            Dispatcher.UIThread.Post(Close);
        }
    }
}
