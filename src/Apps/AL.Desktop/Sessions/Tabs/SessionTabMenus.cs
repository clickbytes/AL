using Avalonia.Controls;

namespace AL.Desktop;

internal sealed record SessionTabCommands(Func<Task> Create, Func<Task> Rename, Func<Task> Recovery,
    Func<Task> Budgets, Func<Task> Catalog);

internal sealed class SessionTabMenus(CatalogWindows windows, ScreenTabMenus screens, Func<bool> canCreate,
    Func<IOpenWindow, SessionTabCommands> commands, Action<Guid> closeSession)
{
    private IOpenWindow Own => windows.Visible.Own;

    internal void Close(Guid id) => closeSession(id);
    internal Task RenameAsync(Guid id) => InSessionAsync(id, target => target.Rename());

    // The menu of a tab acts on the window of its session.
    internal ContextMenu Create(Guid id)
    {
        MenuItem Command(string label, Func<SessionTabCommands, Task> run) =>
            ExplorerMenus.Item(label, () => InSessionAsync(id, run));
        var create = Command("New session…", target => target.Create());
        var close = ExplorerMenus.Item("Close session", () =>
        {
            Close(id);
            return Task.CompletedTask;
        });
        var window = ExplorerMenus.Item("Move to new window", () =>
        {
            InFrame(id)?.Place.MoveToOwn();
            return Task.CompletedTask;
        });
        var menu = new ContextMenu
        {
            Items =
            {
                Command("Rename session…", target => target.Rename()),
                Command("After a restart…", target => target.Recovery()),
                Command("Projects & budgets…", target => target.Budgets()),
                Command("Open session…", target => target.Catalog()),
                create, window, close
            }
        };
        menu.Opening += (_, _) =>
        {
            create.IsEnabled = canCreate();
            window.IsEnabled = InFrame(id)?.Place.CanLeave == true;
        };
        if (id == Own.Workspace.Id && Own.Screens.Views.Count == 1)
            screens.AddCloseScreen(menu, Own.Screens.Views[0].ViewId);
        return menu;
    }

    private IOpenWindow? InFrame(Guid session) =>
        Own.Place.Sessions.FirstOrDefault(window => window.Workspace.Id == session && !window.Phases.IsClosing);

    private Task InSessionAsync(Guid id, Func<SessionTabCommands, Task> run) =>
        Focus(id) is { } window ? run(commands(window)) : Task.CompletedTask;

    internal IOpenWindow? Focus(Guid id)
    {
        var target = id == Own.Workspace.Id ? Own : windows.Find(id);
        if (target is null || target.Phases.IsClosing || target.Phases.IsRestoringLayout) return null;
        target.Navigator.LeavePage();
        target.Navigator.BringForward();
        target.Navigator.RestoreFocus();
        return target;
    }
}
