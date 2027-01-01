using AL.Desktop;

internal static class ResourceFocusChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var life = new StandInLife();
        var navigation = new WindowNavigationState();
        var focus = new ResourceFocus(host, new StandInActivePane(host), new WindowPaneState(), life, navigation);
        Check(!focus.Select(false, false).Visible, "no readings without a view");

        var saved = new InspectedPane(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 42, "first");
        focus.Inspect(saved);
        var flyout = focus.Select(false, false);
        Check(flyout.Inspector && flyout.Target.Exited && flyout.Target.Session == saved.Session &&
            flyout.Target.Writer is null, "lost pane cannot target the active terminal");
        focus.Pin();
        focus.Hide();
        Check(focus.Select(false, true) == flyout && !focus.Select(false, false).Visible, "pin follows dock visibility");

        focus.Row = Guid.NewGuid();
        var page = focus.Select(true, true);
        Check(page.Page && !page.Inspector && page.Target.Session == focus.Row, "page takes priority");
        navigation.Invalidate();
        Check(focus.Select(true, true).Target == page.Target, "inventory redraw preserves the active selection");
        navigation.ViewChanged();
        Check(focus.Select(true, true).Target != page.Target, "navigation invalidates a late sample");
        focus.Unpin();
        Check(focus.Select(false, true).Target.Session == Guid.Empty, "unpin returns to active terminal");

        focus.Inspect(saved);
        focus.Hide();
        Check(focus.Inspected is null && !focus.Pinned, "closing without pinning clears the selection");
        life.Ending = true;
        Check(!focus.Select(true, true).Visible, "closing excludes both views");
    }

    private static void Check(bool success, string what)
    {
        if (!success) throw new InvalidOperationException("Resources focus: " + what);
    }
}
