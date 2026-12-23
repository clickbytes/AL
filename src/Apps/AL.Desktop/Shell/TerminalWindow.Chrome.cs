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
    private Button screenOptions = null!;
    private TextBlock screenActionLabel = null!;
    private Control screenActionIcon = null!;
    private TextBlock screenBusyMark = null!;

    private Border BuildWorkspaceChrome()
    {
        var commands = BuildCommandFinder();
        inspectButton = ChromeButton(WorkspaceIcon.Details, "ToggleInspector", "Session details · Ctrl+Shift+I");
        inspectButton.Click += async (_, _) => await ExecuteShellAsync(ShellAction.Inspector);
        var fullscreen = ChromeButton(WorkspaceIcon.FullScreen, "ToggleFullScreen", "Toggle full screen · F11");
        var theme = ChromeButton(WorkspaceIcon.Theme, "ChooseTerminalTheme", "Choose terminal theme");
        screenOptions = ChromeButton(WorkspaceIcon.ChevronDown, "NewTabOptions", "Screen profiles and running terminals");
        StyleChromeButton(add, "NewTerminalTab", NewScreenAutomationName, WorkspaceIcon.Plus);
        screenActionLabel = Label("New screen", WorkspaceStyle.FontSize, Muted);
        screenActionIcon = WorkspaceStyle.Icon(WorkspaceIcon.Plus);
        screenBusyMark = Label("…", WorkspaceStyle.FontSize, Accent);
        screenBusyMark.IsVisible = false;
        screenBusyMark.HorizontalAlignment = HorizontalAlignment.Center;
        screenBusyMark.VerticalAlignment = VerticalAlignment.Center;
        var iconSlot = new Grid { Width = 14, Height = 14, Children = { screenActionIcon, screenBusyMark } };
        add.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5,
            Children = { iconSlot, screenActionLabel }
        };
        add.Padding = new Thickness(5, 0);
        StyleChromeButton(overview, "ToggleSessionOverview", "Show session overview · Ctrl+Shift+O", WorkspaceIcon.Sidebar);
        StyleChromeButton(connect, "ConnectToSessionHost", "Connect to session host");
        connect.Content = "Connect";
        WorkspaceButtonStyle.SetIcon(connect, WorkspaceIcon.Plug);
        screenOptions.Width = 22;
        sidebar.PropertyChanged += (_, change) =>
        {
            if (change.Property != IsVisibleProperty) return;
            var hint = sidebar.IsVisible ? "Hide session overview · Ctrl+Shift+O" : "Show session overview · Ctrl+Shift+O";
            overview.Background = sidebar.IsVisible ? ThemeSelected : Brushes.Transparent;
            AutomationProperties.SetName(overview, hint);
            ToolTip.SetTip(overview, hint);
        };
        add.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewScreen);
        screenOptions.Click += (_, _) => ShowNewTabOptions(screenOptions);
        overview.Click += async (_, _) => await ExecuteShellAsync(ShellAction.Overview);
        commands.Click += (_, _) => TogglePalette();
        fullscreen.Click += async (_, _) => await ExecuteShellAsync(ShellAction.FullScreen);
        theme.Click += async (_, _) => await ChooseTheme();

        var brand = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        brand.Name = "ToggleAlHome";
        brand.Content = "AL";
        brand.Foreground = Accent;
        brand.FontWeight = FontWeight.Bold;
        AutomationProperties.SetName(brand, "AL Home");
        ToolTip.SetTip(brand, "AL Home · Ctrl+Shift+H");
        brand.Click += (_, _) => ToggleAlHome();
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { brand, overview }
        };
        var screenActions = new StackPanel
        {
            Name = "ScreenActions", Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0),
            Children = { add, screenOptions }
        };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { connect, screenActions, commands, inspectButton, theme, fullscreen, BuildCaptionButtons(Muted) }
        };
        var scrollTabs = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Name = "SessionNavigation",
            Content = sessionTabs, MaxWidth = 160
        };
        var create = ChromeButton(WorkspaceIcon.Plus, "NewSessionTab", "New session");
        create.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewSession);
        var newTab = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Children = { create }
        };
        var tabGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
            Children = { scrollTabs, newTab }
        };
        var drag = CreateCaptionDragRegion();
        var middle = new Grid { Children = { drag, tabGroup } };
        void ArrangeActions()
        {
            screenActionLabel.IsVisible = ClientSize.Width >= 940;
            add.Width = screenActionLabel.IsVisible ? 134 : 26;
            scrollTabs.MaxWidth = Math.Max(0, middle.Bounds.Width - create.Width);
        }
        ArrangeActions();
        middle.SizeChanged += (_, _) => ArrangeActions();
        SizeChanged += (_, _) => ArrangeActions();
        DockPanel.SetDock(tools, Dock.Right);
        var bar = new DockPanel { Height = 33, Children = { navigation, tools, middle } };
        return new Border
        {
            Name = "WorkspaceChrome", Child = bar, Background = Surface, BorderBrush = ThemeBorder,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
    }

    private void ShowNewTabOptions(Control anchor)
    {
        if (!CommandsAvailable || openingScreen) return;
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
        AddAccountItems(menu);

        var current = CapturePaletteTarget(ActiveViewId);
        var actions = ScreenCommands().ToArray();
        var observers = actions.Where(c => c.Id == "terminal.observeBelow").ToArray();
        menu.Section(observers.Length > 0 ? "Running terminals · Read-only" : "Sessions");
        foreach (var command in observers)
        {
            var item = menu.AddAction(command.Target, WorkspaceIcon.Eye);
            ScreenOptionsMenu.ShowTrimmed(item, command.Target);
            AutomationProperties.SetName(item, $"{command.Title} · {command.Target}");
            var guarded = command.When(current);
            item.Click += async (_, _) => await guarded.Execute();
        }
        var browse = menu.AddAction("Browse sessions…", WorkspaceIcon.Sidebar);
        browse.Click += async (_, _) =>
        {
            if (CommandsAvailable) await OpenSessionCatalogAsync();
        };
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
            welcomePaletteShortcut.Text = PaletteShortcutText;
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

    private Button ChromeButton(WorkspaceIcon icon, string name, string tooltip)
    {
        var button = ActionButton("", WorkspaceButtonVariant.Ghost);
        StyleChromeButton(button, name, tooltip, icon);
        return button;
    }

    private void StyleChromeButton(Button button, string name, string tooltip, WorkspaceIcon? icon = null)
    {
        WorkspaceStyle.Compact(button);
        button.Name = name;
        button.Foreground = icon is null ? Text : Muted;
        if (icon is { } symbol)
        {
            button.Width = 26;
            button.Content = WorkspaceStyle.Icon(symbol);
            button.Padding = new Thickness(0);
        }
        AutomationProperties.SetName(button, tooltip);
        ToolTip.SetTip(button, tooltip);
    }
}
