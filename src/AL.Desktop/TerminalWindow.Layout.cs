using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly WorkspaceTabs tabs = new();
    private readonly StackPanel strip = new() { Name = "SessionTabStrip", Orientation = Orientation.Horizontal, Spacing = 1 };
    private readonly Button add = ActionButton("+");
    private readonly Button start = ActionButton("Open terminal");
    private readonly Button resume = ActionButton("Browse sessions");
    private readonly Button overview = ActionButton("Overview");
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
        var manage = ActionButton("Session Manager");
        manage.Click += async (_, _) => await ShowManagerAsync();
        foreach (var action in new[] { start, resume, manage })
        {
            WorkspaceStyle.Compact(action);
            action.Height = WorkspaceStyle.RowHeight;
            action.Padding = new Thickness(8, 0);
            action.Background = Brushes.Transparent;
            action.BorderBrush = action == start ? Accent : ThemeBorder;
            action.BorderThickness = new Thickness(1);
            action.Foreground = action == start ? Accent : Text;
        }
        ToolTip.SetTip(start, "Open the default shell in a new screen · Ctrl+Shift+T");
        resume.Name = "WelcomeBrowseSessions";
        start.Click += async (_, _) => await NewTabAsync();
        resume.Click += async (_, _) => await OpenSessionCatalogAsync();
        welcome.Children.Add(Label(Title!, 20, Text, FontWeight.SemiBold));
        var welcomeDescription = Label("Start a shell or resume a saved session.", 13, Muted);
        welcomeDescription.TextWrapping = TextWrapping.Wrap;
        welcome.Children.Add(welcomeDescription);
        welcome.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0),
            Children = { start, resume, manage }
        });
        var shortcuts = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Spacing = 6 };
        foreach (var (label, keys) in new[] { ("New screen", "Ctrl+Shift+T"), ("Command palette", "Ctrl+Shift+P"),
            ("Explorer", "Ctrl+Shift+O") })
        {
            var key = Label(keys, WorkspaceStyle.FontSize, Muted);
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
        return new Grid { Children = { workspace, palette, alcPanel, search } };
    }

    private void RefreshWorkspace(SessionInfo? current)
    {
        start.IsEnabled = add.IsEnabled;
        RefreshSessionOverview(controller.Sessions, ActiveController, id => panes.Values.Select(pane => pane.Controller).FirstOrDefault(candidate => candidate.Current?.Id == id));
        var preferred = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        start.Content = preferred is null ? "Open terminal" : $"Open {ShellName(preferred)}";
        resume.IsEnabled = controller.Connected && !controller.Busy;
        welcome.IsVisible = current is null && restoredTabSelection is null && !controller.Busy;
        terminalArea.Opacity = current is null ? 0 : 1;
        terminalArea.IsHitTestVisible = current is not null;
        strip.IsEnabled = !controller.Busy;
        UpdateScreenTabLabels();
        if (controller.Busy || ReferenceEquals(entries, controller.Sessions) && selected == current?.Id) return;
        entries = controller.Sessions;
        if (selected != current?.Id)
        {
            activeViewRevision++;
            search.Dismiss(false);
        }
        selected = current?.Id;
        if (controller.Connected)
        {
            foreach (var existing in tabs.Views.ToArray())
            {
                if (existing.IsRestored || entries.Any(session => session.Id == existing.SessionId) ||
                    !layouts.TryGetValue(existing.ViewId, out var layout) ||
                    !layout.TryClose(existing.ViewId, out var remaining)) continue;
                layouts[existing.ViewId] = remaining;
                tabs.KeepLayoutWithoutPrimary(existing.ViewId);
                if (displayedTab == existing.ViewId) restoredTabSelection = existing.ViewId;
                MarkMainSnapshotDirty();
            }
        }
        tabs.Sync(entries, selected);
        var previousTab = displayedTab;
        DisplayTabLayout(tabs.FindView(restoredTabSelection) ?? tabs.FindSession(selected));
        if (previousTab != displayedTab) MarkMainSnapshotDirty();
        foreach (var id in fontSizes.Keys.Where(id => tabs.FindView(id) is null).ToArray())
            fontSizes.Remove(id);
        splitViews.RemoveWhere(id => tabs.FindView(id) is null);
        RefreshScreenRow();
        RenderScreenTabs();
    }
}
