using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia;

namespace AL.Desktop;

internal sealed class ToolbarBindings(TerminalWindow ui)
{
    // Width of title bar that stays free for dragging the window, however many sessions are open.
    private const double CaptionDragSpace = 40;
    internal TabScrolling sessionScrolling = null!;

    private Border BuildWorkspaceChrome()
    {
        var commands = BuildCommandFinder();
        var preferences = ChromeButton(WorkspaceIcon.Settings, "ToggleSettings", "Settings");
        inspectButton = ChromeButton(WorkspaceIcon.Information, "ToggleInspector", "Details");
        var fullscreen = ChromeButton(WorkspaceIcon.FullScreen, "ToggleFullScreen", "Full screen");
        StyleChromeButton(ui.overview, "ToggleSessionOverview", "Explorer", WorkspaceIcon.Explorer);
        ui.InputUi.HintShortcut(ui.overview, "Explorer", WorkspaceActionIds.Explorer);
        ui.InputUi.HintShortcut(inspectButton, "Details", WorkspaceActionIds.Details);
        ui.InputUi.HintShortcut(fullscreen, "Full screen", WorkspaceActionIds.FullScreen);
        AutomationProperties.SetName(ui.overview, "Explorer");
        AutomationProperties.SetName(inspectButton, "Details");
        ShowPanelState(ui.overview, sidebar);
        ShowPanelState(inspectButton, inspectorDock);
        ui.overview.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.Explorer);
        commands.Click += (_, _) => ui.InputUi.TogglePalette();
        preferences.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.Settings);
        inspectButton.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.Details);
        fullscreen.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.FullScreen);

        var brand = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        brand.Name = "ToggleAlHome";
        brand.Content = "AL";
        brand.Foreground = ui.Accent;
        brand.FontWeight = FontWeight.Bold;
        AutomationProperties.SetName(brand, "Home");
        ui.InputUi.HintShortcut(brand, "Home", WorkspaceActionIds.Home);
        brand.Click += (_, _) => ui.Landing.ToggleAlHome();
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { brand, ui.overview }
        };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { commands, preferences, inspectButton, fullscreen, ui.CaptionButtons(ui.Muted) }
        };
        if (VoiceProcess.Installed) tools.Children.Insert(1, ui.AssistantUi.BuildVoiceButton());
        var scrollTabs = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Name = "SessionNavigation", HorizontalAlignment = HorizontalAlignment.Left,
            Content = ui.TabBar.sessionTabs
        };
        sessionScrolling = new TabScrolling(scrollTabs);
        // The tabs scroll before they reach the drag space. The region behind them moves the window.
        var tabArea = new Grid { Margin = new Thickness(0, 0, CaptionDragSpace, 0), Children = { scrollTabs } };
        var middle = new Grid { Children = { ui.CaptionSpacer(), tabArea } };
        // The columns keep the children in their visual order, which the Tab key follows.
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(tools, 2);
        var bar = new Grid
        {
            Height = 33, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Children = { navigation, middle, tools }
        };
        return new Border
        {
            Name = "WorkspaceChrome", Child = bar, Background = ui.Surface, BorderBrush = ui.AppearanceUi.ThemeBorder,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
    }

    internal void ShowNewTabOptions(Control anchor)
    {
        if (!ui.InputUi.CommandsAvailable || ui.Phases.IsOpeningScreen) return;
        var menu = new ScreenOptionsMenu(new ThemeColors(ui.AppearanceUi.committedTheme), ui.AppearanceUi.currentAppearance);
        var preferred = ui.Programs.defaultShell ?? WorkspaceTabs.Preferred(ui.controller.Shells);
        var generation = ui.controller.Generation;
        menu.Section("New screen");
        foreach (var shell in ui.Programs.OfferedShells)
        {
            var name = ui.Programs.ShellChoiceName(shell);
            var profile = menu.AddAction(shell == preferred ? $"{name} · Default" : name,
                WorkspaceIcon.Terminal, ui.InputUi.CanLaunch);
            profile.Click += async (_, _) =>
            {
                if (ui.InputUi.CommandsAvailable && ui.InputUi.CanLaunch && ui.controller.Generation == generation) await ui.ScreenUi.NewTabAsync(shell);
            };
        }
        if (ui.InputUi.LaunchBlocker is { } reason)
            menu.AddAction(reason, WorkspaceIcon.Details, false);
        menu.Section("Agent accounts");
        ui.Agents.BuildAccountMenu().Fill(menu.Items, ui.InputUi.CanLaunch);
        menu.Items.Add(new Separator());
        var reopen = menu.AddAction("Reopen closed screen", WorkspaceIcon.History, ui.Reopening.ReopenBlocker is null);
        reopen.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync("screen.reopen");
        var session = menu.AddAction("New session…", WorkspaceIcon.Plus, ui.InputUi.CanCreateWorkspace);
        session.Click += async (_, _) => await ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.NewSession);

        var current = ui.InputUi.CapturePaletteTarget(ui.InputUi.ActiveViewId);
        var actions = ui.ScreenUi.ScreenCommands().Where(command => command.UnavailableReason is null).ToArray();
        var observers = actions.Where(c => c.Id == "terminal.observeBelow").ToArray();
        if (observers.Length > 0) menu.Section("Running terminals · Read-only");
        foreach (var command in observers)
        {
            var item = menu.AddAction(command.Target, WorkspaceIcon.Eye);
            ScreenOptionsMenu.ShowTrimmed(item, command.Target);
            AutomationProperties.SetName(item, $"Show read-only copy below · {command.Target}");
            var guarded = command.When(current);
            item.Click += async (_, _) => await guarded.Execute();
        }
        var splitActions = actions.Where(c => c.Id is "screen.toggleMaximize" or "screen.showOnly").ToArray();
        if (splitActions.Length > 0)
        {
            menu.Section("Screen layout");
            foreach (var command in splitActions)
            {
                var item = menu.AddAction(command.Title, command.Id == "screen.showOnly" ? WorkspaceIcon.Sidebar : WorkspaceIcon.Maximize);
                var guarded = command.When(current);
                item.Click += async (_, _) => await guarded.Execute();
            }
        }
        menu.Section("Sessions");
        var browse = menu.AddAction("Open session…", WorkspaceIcon.Sidebar);
        browse.Click += async (_, _) =>
        {
            if (ui.InputUi.CommandsAvailable) await ui.SessionsUi.OpenSessionCatalogAsync();
        };
        FlyoutBase.SetAttachedFlyout(anchor, menu);
        menu.ShowAt(anchor);
    }
    internal Action? refreshCommandFinder;

    private Button BuildCommandFinder()
    {
        const string hint = "Find a command or session";
        var button = ChromeButton(WorkspaceIcon.Search, "OpenCommandPalette", hint);
        var label = TerminalWindow.Label(hint, WorkspaceStyle.FontSize, ui.Muted);
        var shortcut = TerminalWindow.Label("", WorkspaceStyle.FontSize, ui.Muted);
        shortcut.Margin = new Thickness(18, 0, 0, 0);
        label.VerticalAlignment = shortcut.VerticalAlignment = VerticalAlignment.Center;
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.Search), label, shortcut }
        };
        button.BorderBrush = ui.AppearanceUi.ThemeBorder;
        button.Height = 20;
        void RefreshFinder()
        {
            var wide = ui.ClientSize.Width > 1100;
            label.IsVisible = wide;
            shortcut.IsVisible = wide && ui.InputUi.paletteShortcut is not null;
            shortcut.Text = ui.InputUi.PaletteShortcutText;
            button.Width = wide ? double.NaN : 26;
            button.Padding = new Thickness(wide ? 6 : 0, 0);
            button.Margin = new Thickness(0, 0, wide ? 4 : 0, 0);
            button.BorderThickness = new Thickness(wide ? 1 : 0);
            ToolTip.SetTip(button, ui.InputUi.paletteShortcut is null ? hint : $"{hint} · {ui.InputUi.PaletteShortcutText}");
        }
        refreshCommandFinder = RefreshFinder;
        RefreshFinder();
        ui.Activated += (_, _) => RefreshFinder();
        ui.SizeChanged += (_, _) => RefreshFinder();
        return button;
    }

    // The button of a side panel is marked while its panel is open, and says so to a screen reader.
    private void ShowPanelState(Button button, Control panel)
    {
        void Show()
        {
            button.Background = panel.IsVisible ? ui.AppearanceUi.ThemeSelected : Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, panel.IsVisible ? "Open" : "Closed");
        }
        panel.PropertyChanged += (_, change) => { if (change.Property == Avalonia.Controls.Window.IsVisibleProperty) Show(); };
        Show();
    }

    internal Button ChromeButton(WorkspaceIcon icon, string name, string tooltip)
    {
        var button = TerminalWindow.ActionButton("", WorkspaceButtonVariant.Ghost);
        StyleChromeButton(button, name, tooltip, icon);
        return button;
    }

    private void StyleChromeButton(Button button, string name, string tooltip, WorkspaceIcon icon)
    {
        WorkspaceStyle.Compact(button);
        button.Name = name;
        button.Foreground = ui.Muted;
        button.Width = 26;
        button.Content = WorkspaceStyle.Icon(icon);
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, tooltip);
        ToolTip.SetTip(button, tooltip);
    }
    internal WorkspaceTabs tabs => ui.navigation.Tabs;
    internal readonly StackPanel strip = new() { Name = "SessionTabStrip", Orientation = Orientation.Horizontal, Spacing = 1 };

    internal Border sidebar => sides.Explorer;

    internal Grid Layout()
    {
        ui.Monitoring.ConfigureResources();
        var toolbar = BuildWorkspaceChrome();
        ui.palette.Dismissed += ui.RestoreWorkspaceFocus;
        ui.palette.Outdated += () =>
        {
            if (!ui.closing) ui.Notify(CommandAvailability.Outdated, NoticeSeverity.Warning);
        };
        ui.alcPanel.Margin = new Thickness(0, 0, 0, WorkspaceStyle.BarHeight + 1);
        ui.SizeChanged += (_, e) => ui.alcPanel.MaxHeight = e.NewSize.Height * 0.56;
        ui.alcPanel.Executed += ui.InputUi.ShowCommandResult;
        // Home waits for these to go before it takes the focus.
        ui.palette.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Window.IsVisibleProperty) ui.Landing.QueueHome(); };
        ui.alcPanel.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Window.IsVisibleProperty) ui.Landing.QueueHome(); };
        sidebar.Width = 216;
        sidebar.Background = ui.Surface;
        sidebar.Child = ui.Explorer.BuildSessionOverview();

        ui.workspaceSurface.Child = ui.PaneUi.BuildPaneSurface();
        var pane = new Grid { Children = { ui.workspaceSurface } };
        ui.Panels.ConnectStatusBar();
        ui.palette.Pending = command => ui.closing || ui.tools.IsVisible || ui.AssistantUi.QuickAskVisible ||
            ui.alcPanel.IsVisible || ui.search.IsVisible ? null : ui.statusBar.Activity.BeginFallback(command.Title);
        DockPanel.SetDock(toolbar, Dock.Top);
        ui.TabBar.BuildScreenRow();
        DockPanel.SetDock(ui.TabBar.screenRow, Dock.Top);
        DockPanel.SetDock(ui.statusBar, Dock.Bottom);
        // Blank terminal space must participate in outside clicks while Ask AL is open.
        var workspace = new DockPanel
        {
            Background = Brushes.Transparent,
            Children = { toolbar, ui.TabBar.screenRow, ui.statusBar, BuildWorkspaceBody(pane) }
        };
        return new AlDialogHost(ui, new Grid { Children = { workspace, ui.AssistantUi.BuildQuickAsk(workspace), ui.palette, ui.alcPanel, ui.search } });
    }

    internal void RefreshWorkspace()
    {
        RefreshScreenLaunchFeedback();
        ui.Explorer.RefreshSessionOverview(ui.controller.Sessions, ui.PaneUi.ActiveController, id => ui.PaneUi.panes.Values.Select(pane => pane.Controller).FirstOrDefault(candidate => candidate.Current?.Id == id));
        ui.Options.RefreshFooters(false);
        strip.IsEnabled = !ui.controller.Busy;
        ui.TabBar.UpdateScreenTabLabels();
        RefreshInventory(ui.controller.Sessions, ui.controller.Connected);
        // The lists of Settings follow the host connection.
        if (ui.tools.Current == "Settings") ui.Options.RefreshSettingsChoices();
        if (ui.tools.Current == "Resources") ui.Monitoring.ShowResourcesHost();
    }

    internal void RefreshScreenLaunchFeedback()
    {
        ui.TabBar.screenRow.ShowState(!ui.closing && ui.InputUi.CanLaunch, !ui.closing && !ui.Phases.IsOpeningScreen, ui.Phases.IsOpeningScreen);
        ui.Landing.ShowHomeLaunch();
        ui.Landing.QueueHome();
    }

    internal void RefreshInventory(IReadOnlyList<SessionInfo> entries, bool connected)
    {
        if (ui.controller.Busy) return;
        ui.Explorer.KeepGoneTerminals(entries, connected);
        if (!ui.navigation.Update(entries, connected)) return;
        var previousTab = ui.PaneUi.displayedTab;
        ui.ScreenUi.DisplayTabLayout(tabs.FindView(ui.navigation.SelectedScreen));
        if (previousTab != ui.PaneUi.displayedTab && connected) ui.Saving.MarkMainSnapshotDirty();
        ui.TabBar.PublishScreenCount();
        ui.TabBar.RenderScreenTabs();
    }
    internal readonly SidePanels sides = new();
    internal Border inspectorDock => sides.Dock;
    private Button inspectButton = null!;
    internal bool narrow => sides.Narrow;
    internal void reflowSides() => sides.Arrange();

    private Grid BuildWorkspaceBody(Grid pane)
    {
        var body = new Grid { Children = { pane, ui.tools, sidebar, inspectorDock } };
        ui.tools.Register(WorkspaceToolHost.HomePage, ui.Landing.BuildHomePage(), ui.Landing.RefreshHomeAsync);
        ui.tools.Register("Sessions", ui.SessionsUi.BuildSessionCatalog(), () => ui.SessionsUi.catalogView.RefreshAsync(ui.Landing.startupRecoveryWorkspace));
        ui.tools.Register(TerminalWindow.AgentHistoryPage, ui.Agents.BuildAgentHistory(), () => ui.Agents.agentHistory.RefreshAsync());
        ui.tools.RegisterOverlay(TerminalWindow.FilesPage, ui.FileTools.BuildFiles(), ui.FileTools.EnterFilesAsync);
        ui.Monitoring.ResourceTools.Page.Register();
        ui.tools.Register(ProgramsBindings.ConnectionsPage, ui.Programs.BuildConnectionsView(), ui.Programs.RefreshConnectionsAsync);
        ui.tools.Register("Settings", ui.Options.BuildSettingsView(), () =>
        {
            ui.Options.RefreshSettingsView();
            ui.Options.settingsView?.OfferPerUserGitBash(ui.PerUserShell.Find());
            return Task.CompletedTask;
        });
        ui.tools.Changed += () =>
        {
            ui.search.Dismiss(false);
            if (ui.alcPanel.IsVisible) ui.alcPanel.Dismiss();
            reflowSides();
            pane.IsEnabled = !ui.tools.IsVisible;
            pane.IsHitTestVisible = !ui.tools.IsVisible;
            pane.Opacity = ui.tools.IsVisible && !ui.tools.IsOverlay ? 0 : 1;
            ui.navigation.Invalidate();
            ui.Refresh();
            if (!ui.tools.IsVisible) ui.RestoreWorkspaceFocus();
        };
        sidebar.HorizontalAlignment = HorizontalAlignment.Left;
        inspectorDock.HorizontalAlignment = HorizontalAlignment.Right;
        inspectorDock.BorderBrush = sidebar.BorderBrush = ui.AppearanceUi.ThemeBorder;
        sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        inspectorDock.BorderThickness = new Thickness(1, 0, 0, 0);
        inspectorDock.Background = ui.Surface;
        inspectorDock.Child = ui.Panels.BuildDock();
        var rail = ui.Panels.rightDock.Rail;
        body.Children.Add(rail);
        void Reflow()
        {
            var fitting = sides.Fit(body.Bounds.Width);
            sidebar.Width = narrow ? 260 : 216;
            sidebar.IsVisible = !ui.Landing.ToolPageHidesExplorer && fitting.Explorer;
            ui.Panels.rightDock.SetCompact(narrow || body.Bounds.Height < 430);
            var showDock = (!ui.tools.IsVisible || ui.tools.IsOverlay) && fitting.Dock;
            rail.IsVisible = showDock && !ui.Panels.rightDock.Pinned;
            var railWidth = rail.IsVisible ? rail.Width : 0;
            var available = body.Bounds.Width - railWidth - (narrow || rail.IsVisible ? 32 : 350 + (sidebar.IsVisible ? sidebar.Width : 0));
            inspectorDock.Width = Math.Min(ui.Panels.dockWidth, Math.Max(WorkspaceDockSnapshot.MinimumWidth, available));
            inspectorDock.Margin = new Thickness(0, 0, railWidth, 0);
            inspectorDock.IsVisible = showDock && (ui.Panels.rightDock.Pinned || ui.Panels.dockPeek);
            ui.tools.ZIndex = ui.tools.IsOverlay ? 1 : 0;
            ui.overview.IsEnabled = !ui.Landing.ToolPageHidesExplorer;
            inspectButton.IsEnabled = !ui.tools.IsVisible;
            var reserved = rail.IsVisible ? railWidth : inspectorDock.IsVisible ? inspectorDock.Width : 0;
            pane.Margin = narrow ? default : new Thickness(sidebar.IsVisible ? sidebar.Width : 0, 0, reserved, 0);
            ui.tools.Margin = ui.tools.IsOverlay ? default : pane.Margin;
            ui.Panels.SyncDock();
            ui.Monitoring.SyncResourceTarget();
        }
        sides.Moved += Reflow;
        body.SizeChanged += (_, _) => Reflow();
        return body;
    }

    internal async Task OpenWorkspaceToolAsync(string tool)
    {
        switch (tool)
        {
            case TerminalWindow.FilesPage when !ui.settings.Current.IsEnabled(DesktopFeature.Files): return;
            case "Settings": await ui.Options.OpenSettingsAsync(); return;
            case TerminalWindow.AgentHistoryPage: await ui.Agents.OpenAgentHistoryAsync(); return;
            case ProgramsBindings.ConnectionsPage: await ui.Programs.OpenConnectionsAsync(); return;
            default: await ui.tools.OpenAsync(tool); break;
        }
    }

    internal void SetInspector(bool visible)
    {
        var returnFocus = !visible && inspectorDock.IsKeyboardFocusWithin;
        var changed = sides.DockWanted != visible;
        ui.Panels.dockPeek = visible && !ui.Panels.rightDock.Pinned;
        sides.WantDock(visible);
        reflowSides();
        if (ui.Panels.dockPeek && !inspectorDock.IsKeyboardFocusWithin) ui.Panels.rightDock.FocusTab();
        if (returnFocus) ui.RestoreWorkspaceFocus();
        if (changed) ui.Saving.MarkMainSnapshotDirty();
    }
}
