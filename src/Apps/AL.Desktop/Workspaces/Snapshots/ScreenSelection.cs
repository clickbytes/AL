namespace AL.Desktop;

internal sealed class ScreenSelection(WindowNavigationState navigation, IRedraw redraw, ILayoutSaver changes,
    IActivePane active, Action dismiss, Func<Guid, Task> dispose, INavigator navigator)
{
    internal bool TrySelect(Guid? viewId)
    {
        if (navigation.Tabs.FindView(viewId) is not { } tab) return false;
        if (navigation.SelectedScreen != tab.ViewId) navigation.ViewChanged();
        navigation.SelectedScreen = tab.ViewId;
        dismiss();
        redraw.Layout();
        active.Terminal.Focus();
        changes.Changed();
        return true;
    }

    internal async Task<bool> TryCloseAsync(Guid viewId)
    {
        if (navigation.Tabs.FindView(viewId) is null) return false;
        var wasActive = navigation.SelectedScreen == viewId;
        var next = navigation.Tabs.RemoveView(viewId);
        if (wasActive)
        {
            navigation.SelectedScreen = null;
            navigation.ViewChanged();
        }
        await dispose(viewId);
        if (wasActive && next is not null) await navigator.ShowScreenAsync(next.ViewId);
        redraw.Layout();
        changes.Changed();
        return true;
    }
}
