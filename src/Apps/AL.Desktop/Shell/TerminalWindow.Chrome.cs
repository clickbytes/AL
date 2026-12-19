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
    private readonly StackPanel screenActions = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel singleScreenActions = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel multipleScreenActions = new() { Orientation = Orientation.Horizontal };

    private Border BuildWorkspaceChrome()
    {
        var commands = BuildCommandFinder();
        inspectButton = ChromeButton(WorkspaceIcon.Details, "ToggleInspector", "Session details · Ctrl+Shift+I");
        inspectButton.Click += async (_, _) => await ExecuteShellAsync(ShellAction.Inspector);
        var fullscreen = ChromeButton(WorkspaceIcon.FullScreen, "ToggleFullScreen", "Toggle full screen · F11");
        var theme = ChromeButton(WorkspaceIcon.Theme, "ChooseTerminalTheme", "Choose terminal theme");
        var options = ChromeButton(WorkspaceIcon.ChevronDown, "NewTabOptions", "More screen and session actions");
        StyleChromeButton(add, "NewTerminalTab", "New screen · Ctrl+Shift+T", WorkspaceIcon.Plus);
        var addLabel = Label("New screen", WorkspaceStyle.FontSize, Muted);
        addLabel.IsVisible = false;
        add.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.Plus), addLabel }
        };
        add.Padding = new Thickness(5, 0);
        StyleChromeButton(overview, "ToggleSessionOverview", "Show session overview · Ctrl+Shift+O", WorkspaceIcon.Sidebar);
        StyleChromeButton(connect, "ConnectToSessionHost", "Connect to session host");
        options.Width = 18;
        sidebar.PropertyChanged += (_, change) =>
        {
            if (change.Property != IsVisibleProperty) return;
            var hint = sidebar.IsVisible ? "Hide session overview · Ctrl+Shift+O" : "Show session overview · Ctrl+Shift+O";
            overview.Background = sidebar.IsVisible ? ThemeSelected : Brushes.Transparent;
            AutomationProperties.SetName(overview, hint);
            ToolTip.SetTip(overview, hint);
        };
        add.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewScreen);
        options.Click += (_, _) => ShowNewTabOptions(options);
        overview.Click += async (_, _) => await ExecuteShellAsync(ShellAction.Overview);
        commands.Click += (_, _) => TogglePalette();
        fullscreen.Click += async (_, _) => await ExecuteShellAsync(ShellAction.FullScreen);
        theme.Click += async (_, _) => await ChooseTheme();

        var brand = Label("AL", WorkspaceStyle.FontSize, Accent, FontWeight.Bold);
        brand.VerticalAlignment = VerticalAlignment.Center;
        brand.Margin = new Thickness(8, 0, 4, 0);
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { brand, overview }
        };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { connect, commands, inspectButton, theme, fullscreen, BuildCaptionButtons() }
        };
        var scrollTabs = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Name = "SessionNavigation",
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Children = { sessionTabs, this.tools.Buttons }
            }, MaxWidth = 160
        };
        var create = ChromeButton(WorkspaceIcon.Plus, "NewSessionTab", "New session");
        create.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewSession);
        screenActions.Children.Add(add);
        screenActions.Children.Add(options);
        singleScreenActions.Children.Add(screenActions);
        singleScreenActions.Margin = new Thickness(12, 0, 0, 0);
        singleScreenActions.VerticalAlignment = VerticalAlignment.Center;
        tools.Children.Insert(0, singleScreenActions);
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
        var drag = new Border { Background = Brushes.Transparent };
        void DragWindow(object? sender, PointerPressedEventArgs e)
        {
            if (WindowState == WindowState.FullScreen || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) ToggleMaximize();
            else BeginMoveDrag(e);
            e.Handled = true;
        }
        brand.PointerPressed += DragWindow;
        drag.PointerPressed += DragWindow;
        var middle = new Grid { Children = { drag, tabGroup } };
        void ArrangeActions()
        {
            var multiple = screenRow.IsVisible;
            var target = multiple ? multipleScreenActions : singleScreenActions;
            if (screenActions.Parent != target)
            {
                (screenActions.Parent as StackPanel)?.Children.Remove(screenActions);
                target.Children.Add(screenActions);
            }
            addLabel.IsVisible = ClientSize.Width >= 940;
            add.Width = addLabel.IsVisible ? 88 : 26;
            scrollTabs.MaxWidth = Math.Max(0, middle.Bounds.Width - create.Width);
        }
        middle.SizeChanged += (_, _) => ArrangeActions();
        screenRow.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) ArrangeActions(); };
        DockPanel.SetDock(tools, Dock.Right);
        var bar = new DockPanel { Height = 33, Children = { navigation, tools, middle } };
        return new Border
        {
            Name = "WorkspaceChrome", Child = bar, Background = Surface, BorderBrush = ThemeBorder,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
    }

    private StackPanel BuildCaptionButtons()
    {
        var minimize = ChromeButton(WorkspaceIcon.Minimize, "MinimizeWindow", "Minimize");
        var maximize = ChromeButton(WorkspaceIcon.Maximize, "MaximizeWindow", "Maximize");
        var close = ChromeButton(WorkspaceIcon.Close, "CloseWindow", "Close window");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { minimize, maximize, close } };
        foreach (var button in buttons.Children.OfType<Button>())
        {
            button.Height = WorkspaceStyle.TitleHeight - 1;
            button.Width = 34;
        }
        minimize.Click += (_, _) => WindowState = WindowState.Minimized;
        maximize.Click += (_, _) => ToggleMaximize();
        close.Click += (_, _) => Close();
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            var maximized = WindowState == WindowState.Maximized;
            maximize.Content = WorkspaceStyle.Icon(maximized ? WorkspaceIcon.Restore : WorkspaceIcon.Maximize);
            AutomationProperties.SetName(maximize, maximized ? "Restore window" : "Maximize window");
            ToolTip.SetTip(maximize, maximized ? "Restore window" : "Maximize window");
            minimize.IsVisible = maximize.IsVisible = WindowState != WindowState.FullScreen;
        };
        return buttons;
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ShowNewTabOptions(Control anchor)
    {
        var menu = new MenuFlyout();
        var screen = new MenuItem { Header = "New screen", IsEnabled = CanLaunch };
        screen.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewScreen);
        menu.Items.Add(screen);
        var current = CapturePaletteTarget(ActiveViewId);
        foreach (var command in ScreenCommands())
        {
            var item = new MenuItem { Header = command.Title };
            var guarded = command.When(current);
            item.Click += async (_, _) => await guarded.Execute();
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var sessions = new MenuItem { Header = "Browse sessions" };
        sessions.Click += async (_, _) => await OpenSessionCatalogAsync();
        menu.Items.Add(sessions);
        var create = new MenuItem { Header = "New session…", IsEnabled = CanCreateWorkspace };
        create.Click += async (_, _) => await ExecuteShellAsync(ShellAction.NewSession);
        menu.Items.Add(create);
        menu.Items.Add(new Separator());
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var generation = controller.Generation;
        foreach (var shell in controller.Shells)
        {
            var profile = new MenuItem { Header = shell == preferred ? $"{ShellName(shell)} · Default" : ShellName(shell) };
            profile.Click += async (_, _) =>
            {
                if (CommandsAvailable && CanLaunch && controller.Generation == generation) await NewTabAsync(shell);
            };
            menu.Items.Add(profile);
        }
        if (controller.Connected && !controller.Busy)
        {
            var discover = new MenuItem { Header = "Discover command-line tools…" };
            discover.Click += async (_, _) =>
            {
                if (CommandsAvailable && !controller.Busy && controller.Connected && controller.Generation == generation)
                    await ChooseCliAsync();
            };
            menu.Items.Add(discover);
        }
        if (!isDiagnostic)
        {
            var newWindow = new MenuItem { Header = "New window" };
            newWindow.Click += (_, _) => new TerminalWindow().Show();
            menu.Items.Add(newWindow);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No shell profiles available", IsEnabled = false });
        Avalonia.Controls.Primitives.FlyoutBase.SetAttachedFlyout(anchor, menu);
        menu.ShowAt(anchor);
    }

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
        RefreshFinder();
        Activated += (_, _) => RefreshFinder();
        SizeChanged += (_, _) => RefreshFinder();
        return button;
    }

    private Button ChromeButton(WorkspaceIcon icon, string name, string tooltip)
    {
        var button = ActionButton("");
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
