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
    private readonly Dictionary<Guid, (Button Button, TextBlock Title, TextBlock Count)> screenTabLabels = [];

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
        DockPanel.SetDock(multipleScreenActions, Dock.Right);
        screenRow.Child = new DockPanel { Children = { multipleScreenActions, navigation } };
        Opened += (_, _) => RefreshSessionTabs();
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
            var button = ActionButton("");
            WorkspaceStyle.Compact(button);
            button.Name = tab.IsRestored ? $"WorkspaceScreen_{tab.ViewId:N}" : $"WorkspaceTab_{tab.SessionId:N}";
            button.Background = Brushes.Transparent;
            button.Height = 23;
            button.MaxWidth = 205;
            button.Padding = new Thickness(12, 0, 10, 0);
            button.Content = new DockPanel { Children = { count, title } };
            button.Click += async (_, _) => await SelectViewAsync(tab.ViewId);
            button.ContextMenu = ScreenTabMenu(tab.ViewId);
            screenTabLabels.Add(tab.ViewId, (button, title, count));
            if (!active)
            {
                strip.Children.Add(button);
                continue;
            }

            var close = ActionButton("");
            WorkspaceStyle.Compact(close);
            close.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
            ToolTip.SetTip(close, "Detach screen · Ctrl+Shift+W");
            AutomationProperties.SetName(close, "Detach screen");
            close.Click += async (_, _) => await CloseViewAsync(tab.ViewId, false);
            close.Background = Brushes.Transparent;
            close.Foreground = Text;
            close.Padding = new Thickness(0);
            close.MinHeight = close.MinWidth = 0;
            close.Height = 23;
            close.Width = 22;
            var selected = new Border
            {
                Background = Surface, BorderBrush = Accent, BorderThickness = new Thickness(0, 0, 0, 2),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { button, close } }
            };
            strip.Children.Add(selected);
            Dispatcher.UIThread.Post(() => selected.BringIntoView(), DispatcherPriority.Loaded);
        }
        UpdateScreenTabLabels();
    }

    private void UpdateScreenTabLabels()
    {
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
            labels.Title.Text = name;
            var count = layout?.Panes.Count ?? 1;
            labels.Count.Text = count > 1 ? $"×{count}" : "";
            labels.Count.IsVisible = count > 1;
            var detail = session is null ? "" : session.Exited ? " · Exited" : $" · PID {session.ProcessId}";
            var hint = $"{name} · {count} {(count == 1 ? "pane" : "panes")}" +
                (profile is null ? "" : $" · {ShellName(profile)}") + detail;
            AutomationProperties.SetName(labels.Button, hint);
            ToolTip.SetTip(labels.Button, hint);
        }
    }

    private ContextMenu ScreenTabMenu(Guid id)
    {
        var detach = new MenuItem { Header = "Detach screen" };
        detach.Click += async (_, _) => await CloseViewAsync(id, false);
        var end = new MenuItem { Header = "End terminal…", IsEnabled = displayedTab == id && ActiveController.CanWrite };
        end.Click += async (_, _) => { if (displayedTab == id && ActiveController.CanWrite) await CloseTabAsync(true); };
        var menu = new ContextMenu { Items = { RenameItem("Rename screen…", () => RenameNodeAsync(id, null)), detach, end } };
        menu.Opening += (_, _) => end.IsEnabled = displayedTab == id && ActiveController.CanWrite;
        return menu;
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
        var groups = windows.Where(w => w == this || !w.restoringMainSnapshot && w.tabs.Views.Count > 0)
            .GroupBy(w => w.Workspace.Id);
        foreach (var group in groups)
        {
            var id = group.Key;
            var current = id == Workspace.Id;
            var count = group.Sum(w => w.tabs.Views.Count);
            var context = group.First().Workspace;
            var title = context.DisplayName ??= NextSessionTitle(windows);
            var caption = Label(title, WorkspaceStyle.FontSize, current ? Text : Muted,
                current ? FontWeight.SemiBold : FontWeight.Normal);
            caption.MaxWidth = 160;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { caption } };
            if (count > 0) content.Children.Add(Label($"{count} {(count == 1 ? "screen" : "screens")}", 11, current ? Accent : Muted));
            var button = ActionButton("");
            WorkspaceStyle.Compact(button);
            button.Name = $"FullSessionTab_{id:N}";
            button.Content = content;
            button.Padding = new Thickness(10, 0);
            button.Height = 31;
            button.Background = current ? ThemeSelected : Brushes.Transparent;
            button.BorderBrush = current ? Accent : Brushes.Transparent;
            button.BorderThickness = new Thickness(0, 0, 0, 2);
            button.CornerRadius = new CornerRadius(5, 5, 0, 0);
            var hint = $"{title} · {count} {(count == 1 ? "screen" : "screens")}";
            AutomationProperties.SetName(button, hint);
            ToolTip.SetTip(button, hint);
            button.Click += (_, _) => FocusOpenSession(id);
            if (current) button.ContextMenu = SessionTabMenu();
            sessionTabs.Children.Add(button);
            if (current) Dispatcher.UIThread.Post(() => button.BringIntoView(), DispatcherPriority.Loaded);
        }
    }

    private static string NextSessionTitle(TerminalWindow[] windows)
    {
        var index = 1;
        while (windows.Any(w => w.Workspace.DisplayName == $"Session {index}")) index++;
        return $"Session {index}";
    }

    private ContextMenu SessionTabMenu()
    {
        var browse = new MenuItem { Header = "Browse sessions" };
        browse.Click += async (_, _) => await OpenSessionCatalogAsync();
        var create = new MenuItem { Header = "New session…" };
        create.Click += async (_, _) => await NewSessionAsync();
        var budgets = new MenuItem { Header = "Projects & budgets…" };
        budgets.Click += async (_, _) => await OpenBudgetsAsync();
        var menu = new ContextMenu { Items = { RenameItem("Rename session…", RenameSessionAsync), ManagerItem(), RecoveryMenuItem(), budgets, browse, create } };
        if (tabs.Views.Count == 1)
        {
            var id = tabs.Views[0].ViewId;
            var detachScreen = new MenuItem { Header = "Detach screen" };
            detachScreen.Click += async (_, _) => await CloseViewAsync(id, false);
            menu.Items.Add(detachScreen);
            var endTerminal = new MenuItem { Header = "End terminal…" };
            menu.Opening += (_, _) => endTerminal.IsEnabled = displayedTab == id && ActiveController.CanWrite;
            endTerminal.Click += async (_, _) => { if (displayedTab == id && ActiveController.CanWrite) await CloseTabAsync(true); };
            menu.Items.Add(endTerminal);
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
