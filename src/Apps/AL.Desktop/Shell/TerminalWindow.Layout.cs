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
    private bool openingScreen;
    private readonly Button overview = ActionButton("Explorer", WorkspaceButtonVariant.Ghost);
    private readonly TerminalSearchPanel search = new();
    private readonly CommandPalette palette = new();
    private readonly Border sidebar = new() { IsVisible = false };
    private Grid Layout()
    {
        tools = new WorkspaceToolHost(ThemeBackground, Text, Muted, Accent, ThemeSelected);
        ConfigureResources();
        var toolbar = BuildWorkspaceChrome();
        palette.Dismissed += RestoreWorkspaceFocus;
        palette.Outdated += () =>
        {
            if (!closing) Notify(CommandAvailability.Outdated, NoticeSeverity.Warning);
        };
        alcPanel.Margin = new Thickness(0, 0, 0, WorkspaceStyle.BarHeight + 1);
        SizeChanged += (_, e) => alcPanel.MaxHeight = e.NewSize.Height * 0.56;
        alcPanel.Executed += ShowCommandResult;
        search.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) RefreshInputTarget(); };
        palette.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) RefreshInputTarget(); };
        // Home waits for these to go before it takes the focus.
        palette.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) QueueHome(); };
        alcPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) QueueHome(); };
        sidebar.Width = 216;
        sidebar.Background = Surface;
        sidebar.Child = BuildSessionOverview();

        workspaceSurface.Child = BuildPrimaryPane();
        var pane = new Grid { Children = { workspaceSurface } };
        var statusBar = BuildInputBar();
        palette.Pending = command => closing || tools.IsVisible || QuickAskVisible ||
            alcPanel.IsVisible || search.IsVisible ? null : statusBar.Activity.BeginFallback(command.Title);
        sidebar.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty) RefreshInputTarget();
        };
        DockPanel.SetDock(toolbar, Dock.Top);
        BuildScreenRow();
        DockPanel.SetDock(screenRow, Dock.Top);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        // Blank terminal space must participate in outside clicks while Ask AL is open.
        var workspace = new DockPanel
        {
            Background = Brushes.Transparent,
            Children = { toolbar, screenRow, statusBar, BuildWorkspaceBody(pane) }
        };
        return new AlDialogHost(this, new Grid { Children = { workspace, BuildQuickAsk(workspace), palette, alcPanel, search } });
    }

    private void RefreshWorkspace(SessionInfo? current)
    {
        RefreshScreenLaunchFeedback();
        RefreshSessionOverview(controller.Sessions, ActiveController, id => panes.Values.Select(pane => pane.Controller).FirstOrDefault(candidate => candidate.Current?.Id == id));
        terminalArea.Opacity = current is null ? 0 : 1;
        terminalArea.IsHitTestVisible = current is not null;
        RefreshFooters(false);
        strip.IsEnabled = !controller.Busy;
        UpdateScreenTabLabels();
        RefreshInventory(controller.Sessions, current, controller.Connected);
        // The lists of Settings follow the host connection.
        if (tools.Current == "Settings") RefreshSettingsChoices();
        if (tools.Current == "Resources") ShowResourcesHost();
    }

    private void RefreshScreenLaunchFeedback()
    {
        screenRow.ShowState(!closing && CanLaunch, !closing && !openingScreen, openingScreen);
        ShowHomeLaunch();
        QueueHome();
    }

    internal void RefreshInventory(IReadOnlyList<SessionInfo> entries, SessionInfo? current, bool connected)
    {
        if (controller.Busy) return;
        // Before the screens follow the list of the host, which would drop the ones whose terminals are gone.
        entries = KeepGoneTerminals(entries, connected);
        if (!navigation.Update(entries, current?.Id, connected, out var changed)) return;
        if (changed) search.Dismiss(false);
        var layoutChanged = navigation.Synchronize(entries, connected, layouts, displayedTab);
        var previousTab = displayedTab;
        DisplayTabLayout(tabs.FindView(navigation.RestoredScreen) ?? tabs.FindSession(selected));
        if (layoutChanged || (previousTab != displayedTab && connected)) MarkMainSnapshotDirty();
        foreach (var id in fontSizes.Keys.Where(id => tabs.FindView(id) is null).ToArray())
            fontSizes.Remove(id);
        splitViews.RemoveWhere(id => tabs.FindView(id) is null);
        PublishScreenCount();
        RenderScreenTabs();
    }
}
