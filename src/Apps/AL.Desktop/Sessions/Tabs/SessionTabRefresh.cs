namespace AL.Desktop;

/// <summary>All windows render from the same inventory, including agent badges for sessions shared across frames.</summary>
internal sealed class SessionTabRefresh(IOpenWindows windows, Action<IOpenWindow, IReadOnlyList<IOpenWindow>> show)
{
    private int publishedScreens = -1;

    internal void PublishCount(bool visible)
    {
        if (publishedScreens == windows.Own.Screens.Views.Count) return;
        publishedScreens = windows.Own.Screens.Views.Count;
        if (visible) Refresh();
    }

    internal void Rename(Guid id, string name)
    {
        foreach (var window in windows.All.Where(w => w.Workspace.Id == id))
            window.Workspace.DisplayName = name;
        Refresh();
    }

    internal void Refresh()
    {
        var open = windows.All;
        foreach (var window in open) show(window, open);
    }
}
