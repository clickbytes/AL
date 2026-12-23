using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceTabs tabs => navigation.Tabs;
    private readonly StackPanel strip = new() { Name = "SessionTabStrip", Orientation = Orientation.Horizontal, Spacing = 1 };
    private readonly Button add = ActionButton("+", WorkspaceButtonVariant.Ghost);
    private readonly Button start = WorkspaceButtonStyle.Create();
    private readonly TextBlock startLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock welcomePaletteShortcut = new() { FontSize = WorkspaceStyle.FontSize };
    private readonly Button resume = WorkspaceButtonStyle.Create();
    private readonly Button welcomeManager = WorkspaceButtonStyle.Create();
    private bool openingScreen;
    private readonly Button overview = ActionButton("Overview", WorkspaceButtonVariant.Ghost);
    private readonly TerminalSearchPanel search = new();
    private readonly CommandPalette palette = new();
    private readonly Border sidebar = new() { IsVisible = false };
    private readonly StackPanel welcome = new()
    {
        Name = "WorkspaceWelcome", VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 470, Margin = new Thickness(18), Spacing = 8
    };

    private Grid Layout()
    {
        tools = new WorkspaceToolHost(ThemeBackground, Text, Muted, Accent, ThemeSelected);
        ConfigureResources();
        var toolbar = BuildWorkspaceChrome();
        palette.Dismissed += RestoreWorkspaceFocus;
        alcPanel.Margin = new Thickness(0, 0, 0, WorkspaceStyle.BarHeight + 1);
        SizeChanged += (_, e) => alcPanel.MaxHeight = e.NewSize.Height * 0.56;
        alcPanel.ResultChanged += (message, failed) =>
        {
            status.Text = message;
            status.Foreground = failed ? ThemeAlert : Muted;
        };
        alcPanel.Dismissed += () =>
        {
            status.Text = ActiveController.Message;
            status.Foreground = Muted;
        };
        search.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) RefreshInputTarget(); };
        palette.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) RefreshInputTarget(); };
        sidebar.Width = 216;
        sidebar.Background = Surface;
        sidebar.Child = BuildSessionOverview();

        start.Name = "WelcomeNewTerminal";
        start.Content = WorkspaceButtonStyle.WithIcon(startLabel, WorkspaceIcon.Terminal);
        resume.Content = "Browse sessions";
        welcomeManager.Content = "Session Manager";
        welcomeManager.Click += async (_, _) => await ShowManagerAsync();
        ToolTip.SetTip(start, "Open the default shell in a new screen · Ctrl+Shift+T");
        resume.Name = "WelcomeBrowseSessions";
        start.Click += async (_, _) => await NewTabAsync();
        resume.Click += async (_, _) => await OpenSessionCatalogAsync();
        welcome.Children.Add(Label(Title!, 20, Text, FontWeight.SemiBold));
        var welcomeDescription = Label("Start a shell or resume a saved session.", 13, Muted);
        welcomeDescription.TextWrapping = TextWrapping.Wrap;
        welcome.Children.Add(welcomeDescription);
        welcomeAgent = BuildAgentStartButton("WelcomeStartAgent", WorkspaceButtonStyle.Create());
        welcome.Children.Add(new WrapPanel
        {
            ItemSpacing = 8, LineSpacing = 6, Margin = new Thickness(0, 4, 0, 0),
            Children = { start, resume, welcomeAgent.Button, welcomeManager }
        });
        var shortcuts = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Spacing = 6 };
        welcomePaletteShortcut.Foreground = Muted;
        foreach (var (label, key) in new[] { ("New screen", Label("Ctrl+Shift+T", WorkspaceStyle.FontSize, Muted)),
            ("Command palette", welcomePaletteShortcut), ("Explorer", Label("Ctrl+Shift+O", WorkspaceStyle.FontSize, Muted)) })
        {
            DockPanel.SetDock(key, Dock.Right);
            shortcuts.Children.Add(new DockPanel { Children = { key, Label(label, WorkspaceStyle.FontSize, Text) } });
        }
        welcome.Children.Add(new Border { BorderBrush = ThemeBorder, BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 10, 0, 0), Child = shortcuts });
        workspaceSurface.Child = BuildPrimaryPane();
        var pane = new Grid { Children = { workspaceSurface, welcome } };
        var statusBar = BuildInputBar();
        DockPanel.SetDock(toolbar, Dock.Top);
        BuildScreenRow();
        DockPanel.SetDock(screenRow, Dock.Top);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        var workspace = new DockPanel { Children = { toolbar, screenRow, statusBar, BuildWorkspaceBody(pane) } };
        return new AlDialogHost(this, new Grid { Children = { workspace, palette, alcPanel, search } });
    }

    private void RefreshWorkspace(SessionInfo? current)
    {
        RefreshScreenLaunchFeedback();
        RefreshSessionOverview(controller.Sessions, ActiveController, id => panes.Values.Select(pane => pane.Controller).FirstOrDefault(candidate => candidate.Current?.Id == id));
        resume.IsEnabled = controller.Connected && !controller.Busy;
        welcome.IsVisible = current is null && navigation.RestoredScreen is null && !controller.Busy;
        terminalArea.Opacity = current is null ? 0 : 1;
        terminalArea.IsHitTestVisible = current is not null;
        RefreshFooters(false);
        strip.IsEnabled = !controller.Busy;
        UpdateScreenTabLabels();
        RefreshInventory(controller.Sessions, current, controller.Connected);
    }

    private void RefreshScreenLaunchFeedback()
    {
        start.IsEnabled = add.IsEnabled = !closing && CanLaunch;
        screenOptions.IsEnabled = !closing && !openingScreen;
        screenActionIcon.IsVisible = !openingScreen;
        screenBusyMark.IsVisible = openingScreen;
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var launchLabel = preferred is null ? "Open terminal" : $"Open {ShellChoiceName(preferred)}";
        const string pending = "Opening screen…";
        OperationButtonState.SetLabel(start, launchLabel, openingScreen ? pending : null, startLabel);
        OperationButtonState.SetLabel(add, "New screen", openingScreen ? pending : null, screenActionLabel,
            idleAutomationName: NewScreenAutomationName);
    }

    private const string NewScreenAutomationName = "New screen · Ctrl+Shift+T";

    internal void RefreshInventory(IReadOnlyList<SessionInfo> entries, SessionInfo? current, bool connected)
    {
        if (controller.Busy || !navigation.Update(entries, current?.Id, connected, out var changed)) return;
        if (changed) search.Dismiss(false);
        var layoutChanged = navigation.Synchronize(entries, connected, layouts, displayedTab);
        var previousTab = displayedTab;
        DisplayTabLayout(tabs.FindView(navigation.RestoredScreen) ?? tabs.FindSession(selected));
        if (layoutChanged || (previousTab != displayedTab && connected)) MarkMainSnapshotDirty();
        foreach (var id in fontSizes.Keys.Where(id => tabs.FindView(id) is null).ToArray())
            fontSizes.Remove(id);
        splitViews.RemoveWhere(id => tabs.FindView(id) is null);
        RefreshScreenRow();
        RenderScreenTabs();
    }
}
