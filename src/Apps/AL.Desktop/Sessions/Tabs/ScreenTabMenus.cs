using Avalonia.Controls;

namespace AL.Desktop;

internal sealed record ScreenTabActions(Func<Guid, Task> Close, Func<Guid, Task> Background, Func<Guid, Task> Rename,
    Func<Guid, Task> MoveToWindow, Func<Task> Reopen, Func<bool> CanReopen);

/// <summary>Menus shared by the screen strip, the Explorer and the single-screen session tab.</summary>
internal sealed class ScreenTabMenus(IOpenWindow own, IRedraw redraw, ILayoutSaver layout,
    Action render, ScreenTabActions actions)
{
    internal ScreenTabActions Actions { get; } = actions;

    internal ContextMenu Create(Guid id)
    {
        int Index() => own.Screens.Views.TakeWhile(tab => tab.ViewId != id).Count();
        var left = ExplorerMenus.Item("Move left", () =>
        {
            Move(id, Index() - 1);
            return Task.CompletedTask;
        });
        var right = ExplorerMenus.Item("Move right", () =>
        {
            Move(id, Index() + 1);
            return Task.CompletedTask;
        });
        var window = ExplorerMenus.Item("Move to new window", () => MoveScreenToNewWindowAsync(id));
        var reopen = ExplorerMenus.Item("Reopen closed screen", Actions.Reopen);
        var menu = new ContextMenu { Items = { ExplorerMenus.Item("Rename screen…", () => Actions.Rename(id)), left, right, window } };
        AddCloseScreen(menu, id);
        menu.Items.Add(reopen);
        menu.Opening += (_, _) =>
        {
            var index = Index();
            left.IsEnabled = index > 0;
            right.IsEnabled = index < own.Screens.Views.Count - 1;
            window.IsEnabled = own.Screens.Views.Count > 1 && own.Host.Connected;
            reopen.IsEnabled = Actions.CanReopen();
        };
        return menu;
    }

    internal void AddCloseScreen(ContextMenu menu, Guid screen)
    {
        var close = new MenuItem { Header = "Close screen" };
        close.Click += async (_, _) => await Actions.Close(screen);
        var background = new MenuItem { Header = "Move to background" };
        background.Click += async (_, _) => await Actions.Background(screen);
        menu.Items.Add(close);
        menu.Items.Add(background);
    }

    internal void Move(Guid screen, int index)
    {
        if (own.Phases.IsClosing || own.Phases.IsReceivingScreens || !own.Screens.Move(screen, index)) return;
        redraw.Layout();
        render();
        layout.Changed();
    }

    // Only the screen that shows can move, so it is selected first.
    private async Task MoveScreenToNewWindowAsync(Guid screen)
    {
        if (own.Panes.DisplayedScreen != screen) await own.Navigator.ShowScreenAsync(screen);
        await Actions.MoveToWindow(screen);
    }
}
