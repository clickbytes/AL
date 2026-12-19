using AL.Desktop;
using AL.Session.Contracts;

internal static class WindowNavigationChecks
{
    internal static void Run()
    {
        var navigation = new WindowNavigationState();
        var terminal = new SessionInfo(Guid.NewGuid(), "cmd", 11, 0, 1, true, false);
        SessionInfo[] entries = [terminal];
        var layouts = new Dictionary<Guid, WorkspaceLayout>();
        Require(navigation.Update(entries, terminal.Id, true, out var changed) && changed);
        navigation.Synchronize(entries, true, layouts, null);
        var screen = navigation.Tabs.Views.Single().ViewId;
        var first = new WorkspacePane(screen, terminal.Id);
        var second = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        if (!WorkspaceLayout.TryRestore(first, screen, out var original))
            throw new InvalidOperationException("Could not prepare the initial layout.");
        Require(original.TrySplit(screen, second, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, out var split));
        layouts[screen] = split;
        Require(!navigation.Update(entries, terminal.Id, true, out _));

        SessionInfo[] empty = [];
        Require(navigation.Update(empty, null, false, out changed) && changed);
        Require(!navigation.Synchronize(empty, false, layouts, screen));
        Require(navigation.Tabs.FindSession(terminal.Id)?.ViewId == screen && layouts[screen] == split);
        Require(navigation.Update(empty, null, true, out changed) && !changed);
        Require(navigation.Synchronize(empty, true, layouts, screen));
        Require(navigation.Tabs.FindView(screen)?.IsRestored == true && navigation.RestoredScreen == screen);
        Require(layouts[screen].Panes.Single() == second && layouts[screen].ActivePaneId == second.PaneId);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Screen identity changed during inventory reconciliation.");
    }
}
