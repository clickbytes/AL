using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // Width of title bar that stays free for dragging the window, however many sessions are open.
    private const double CaptionDragSpace = 40;
    private TabScrolling sessionScrolling = null!;

    private Border BuildWorkspaceChrome()
    {
        var commands = BuildCommandFinder();
        var preferences = ChromeButton(WorkspaceIcon.Settings, "ToggleSettings", "Settings");
        inspectButton = ChromeButton(WorkspaceIcon.Information, "ToggleInspector", "Details");
        var fullscreen = ChromeButton(WorkspaceIcon.FullScreen, "ToggleFullScreen", "Full screen");
        StyleChromeButton(overview, "ToggleSessionOverview", "Explorer", WorkspaceIcon.Explorer);
        HintShortcut(overview, "Explorer", WorkspaceActionIds.Explorer);
        HintShortcut(inspectButton, "Details", WorkspaceActionIds.Details);
        HintShortcut(fullscreen, "Full screen", WorkspaceActionIds.FullScreen);
        AutomationProperties.SetName(overview, "Explorer");
        AutomationProperties.SetName(inspectButton, "Details");
        ShowPanelState(overview, sidebar);
        ShowPanelState(inspectButton, inspectorDock);
        overview.Click += async (_, _) => await RunCommandAsync(WorkspaceActionIds.Explorer);
        commands.Click += (_, _) => TogglePalette();
        preferences.Click += async (_, _) => { if (CommandsAvailable) await OpenSettingsAsync(); };
        inspectButton.Click += async (_, _) => await RunCommandAsync(WorkspaceActionIds.Details);
        fullscreen.Click += async (_, _) => await RunCommandAsync(WorkspaceActionIds.FullScreen);

        var brand = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        brand.Name = "ToggleAlHome";
        brand.Content = "AL";
        brand.Foreground = Accent;
        brand.FontWeight = FontWeight.Bold;
        AutomationProperties.SetName(brand, "Home");
        HintShortcut(brand, "Home", WorkspaceActionIds.Home);
        brand.Click += (_, _) => ToggleAlHome();
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { brand, overview }
        };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { commands, preferences, inspectButton, fullscreen, BuildCaptionButtons(Muted) }
        };
        if (VoiceProcess.Installed) tools.Children.Insert(1, BuildVoiceButton());
        var scrollTabs = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Name = "SessionNavigation", HorizontalAlignment = HorizontalAlignment.Left,
            Content = sessionTabs
        };
        sessionScrolling = new TabScrolling(scrollTabs);
        // The tabs scroll before they reach the drag space. The region behind them moves the window.
        var tabArea = new Grid { Margin = new Thickness(0, 0, CaptionDragSpace, 0), Children = { scrollTabs } };
        var middle = new Grid { Children = { CreateCaptionDragRegion(), tabArea } };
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
            Name = "WorkspaceChrome", Child = bar, Background = Surface, BorderBrush = ThemeBorder,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
    }

    private void ShowNewTabOptions(Control anchor)
    {
        if (!CommandsAvailable || Phases.IsOpeningScreen) return;
        var menu = new ScreenOptionsMenu(new ThemeColors(committedTheme), currentAppearance);
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var generation = controller.Generation;
        menu.Section("New screen");
        foreach (var shell in OfferedShells)
        {
            var name = ShellChoiceName(shell);
            var profile = menu.AddAction(shell == preferred ? $"{name} · Default" : name,
                WorkspaceIcon.Terminal, CanLaunch);
            profile.Click += async (_, _) =>
            {
                if (CommandsAvailable && CanLaunch && controller.Generation == generation) await NewTabAsync(shell);
            };
        }
        if (LaunchBlocker is { } reason)
            menu.AddAction(reason, WorkspaceIcon.Details, false);
        menu.Section("Agent accounts");
        BuildAccountMenu().Fill(menu.Items, CanLaunch);
        menu.Items.Add(new Separator());
        var reopen = menu.AddAction("Reopen closed screen", WorkspaceIcon.History, ReopenBlocker is null);
        reopen.Click += async (_, _) =>
        {
            if (CommandsAvailable) await ReopenClosedScreenAsync();
        };
        var session = menu.AddAction("New session…", WorkspaceIcon.Plus, CanCreateWorkspace);
        session.Click += async (_, _) => await RunCommandAsync(WorkspaceActionIds.NewSession);

        var current = CapturePaletteTarget(ActiveViewId);
        var actions = ScreenCommands().Where(command => command.UnavailableReason is null).ToArray();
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
            if (CommandsAvailable) await OpenSessionCatalogAsync();
        };
        FlyoutBase.SetAttachedFlyout(anchor, menu);
        menu.ShowAt(anchor);
    }

    private Action? refreshCommandFinder;

    private Button BuildCommandFinder()
    {
        const string hint = "Find a command or session";
        var button = ChromeButton(WorkspaceIcon.Search, "OpenCommandPalette", hint);
        var label = Label(hint, WorkspaceStyle.FontSize, Muted);
        var shortcut = Label("", WorkspaceStyle.FontSize, Muted);
        shortcut.Margin = new Thickness(18, 0, 0, 0);
        label.VerticalAlignment = shortcut.VerticalAlignment = VerticalAlignment.Center;
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.Search), label, shortcut }
        };
        button.BorderBrush = ThemeBorder;
        button.Height = 20;
        void RefreshFinder()
        {
            var wide = ClientSize.Width > 1100;
            label.IsVisible = wide;
            shortcut.IsVisible = wide && paletteShortcut is not null;
            shortcut.Text = PaletteShortcutText;
            button.Width = wide ? double.NaN : 26;
            button.Padding = new Thickness(wide ? 6 : 0, 0);
            button.Margin = new Thickness(0, 0, wide ? 4 : 0, 0);
            button.BorderThickness = new Thickness(wide ? 1 : 0);
            ToolTip.SetTip(button, paletteShortcut is null ? hint : $"{hint} · {PaletteShortcutText}");
        }
        refreshCommandFinder = RefreshFinder;
        RefreshFinder();
        Activated += (_, _) => RefreshFinder();
        SizeChanged += (_, _) => RefreshFinder();
        return button;
    }

    // The button of a side panel is marked while its panel is open, and says so to a screen reader.
    private void ShowPanelState(Button button, Control panel)
    {
        void Show()
        {
            button.Background = panel.IsVisible ? ThemeSelected : Brushes.Transparent;
            AutomationProperties.SetItemStatus(button, panel.IsVisible ? "Open" : "Closed");
        }
        panel.PropertyChanged += (_, change) => { if (change.Property == IsVisibleProperty) Show(); };
        Show();
    }

    private Button ChromeButton(WorkspaceIcon icon, string name, string tooltip)
    {
        var button = ActionButton("", WorkspaceButtonVariant.Ghost);
        StyleChromeButton(button, name, tooltip, icon);
        return button;
    }

    private void StyleChromeButton(Button button, string name, string tooltip, WorkspaceIcon icon)
    {
        WorkspaceStyle.Compact(button);
        button.Name = name;
        button.Foreground = Muted;
        button.Width = 26;
        button.Content = WorkspaceStyle.Icon(icon);
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, tooltip);
        ToolTip.SetTip(button, tooltip);
    }
}
