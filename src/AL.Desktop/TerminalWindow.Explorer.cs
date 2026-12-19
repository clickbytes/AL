using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly Dictionary<Guid, string> screenNames = [];
    private readonly Dictionary<Guid, string> paneNames = [];

    private string ScreenTitle(Guid id, int index) => screenNames.GetValueOrDefault(id) ?? $"Screen {index + 1}";

    private static MenuItem RenameItem(string label, Func<Task> action)
    {
        var item = new MenuItem { Header = label };
        item.Click += async (_, _) => await action();
        return item;
    }

    private async Task RenameSessionAsync()
    {
        if (closing || restoringMainSnapshot) return;
        var name = await WorkspaceSnapshotDialog.NameAsync(this, "Rename session", "Session name", "Rename", Workspace.DisplayName);
        if (closing || name is null) return;
        try
        {
            await Task.Run(() => WorkspaceStorage.Catalog().SetName(Workspace.Id, name));
            RenameOpenSession(Workspace.Id, name);
            if (!closing && tools.Current == "Sessions") await catalogView.RefreshAsync(Workspace.Id);
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) controller.SetMessage($"Could not rename session. {failure.Message}");
        }
    }

    private async Task RenameNodeAsync(Guid screen, Guid? pane)
    {
        bool Exists() => !closing && !splitting && !restoringMainSnapshot && tabs.FindView(screen) is not null &&
            (pane is null || layouts.GetValueOrDefault(screen)?.Panes.Any(p => p.PaneId == pane) == true);
        if (!Exists()) return;
        var names = pane is null ? screenNames : paneNames;
        var key = pane ?? screen;
        var title = pane is null ? "Rename screen" : "Rename terminal";
        var value = await WorkspaceSnapshotDialog.NameAsync(this, title, "Display name", "Rename", names.GetValueOrDefault(key));
        if (value is null || !Exists()) return;
        names[key] = value;
        if (pane is Guid paneId && panes.TryGetValue(paneId, out var view)) view.SetDisplayName(value);
        RefreshPrimaryPaneHeader();
        MarkMainSnapshotDirty();
        RefreshSessionTabs();
        RefreshInputTarget();
    }

    internal ContextMenu CreateExplorerMenu(OverviewNode node)
    {
        if (node.Screen == Guid.Empty) return SessionTabMenu();
        if (node.Pane is not Guid pane) return ScreenTabMenu(node.Screen);
        var focus = new MenuItem { Header = "Focus terminal" };
        focus.Click += async (_, _) => await SelectOverviewNodeAsync(node);
        var rename = RenameItem("Rename terminal…", () => RenameNodeAsync(node.Screen, pane));
        var end = new MenuItem { Header = "End terminal…" };
        bool CanEnd() => !closing && !controller.Busy && !tools.IsVisible && displayedTab == node.Screen &&
            ActiveLayout?.ActivePaneId == pane && ActiveController.CanWrite;
        end.Click += async (_, _) => { if (CanEnd()) await CloseTabAsync(true); };
        var menu = new ContextMenu { Items = { focus, rename, end } };
        menu.Opening += (_, _) => end.IsEnabled = CanEnd();
        return menu;
    }

    internal async Task OpenExplorerNodeAsync(OverviewNode node)
    {
        if (closing || restoringMainSnapshot || !IsVisible) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (node.Screen == Guid.Empty) FocusOpenSession(Workspace.Id);
        else await SelectOverviewNodeAsync(node);
    }

    internal Task RenameExplorerNodeAsync(OverviewNode node) =>
        node.Screen == Guid.Empty ? RenameSessionAsync() : RenameNodeAsync(node.Screen, node.Pane);

}
