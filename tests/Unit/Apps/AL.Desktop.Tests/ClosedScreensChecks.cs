using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class ClosedScreensChecks
{
    internal static void Run()
    {
        CheckClosedScreens();
        CheckMove();
        Console.WriteLine("PASS closed screens come back newest first, and screen tabs move");
    }

    private static void CheckClosedScreens()
    {
        var closed = new ClosedScreens();
        Require(closed.Count == 0 && closed.Take() is null, "Nothing was closed yet.");
        var screens = Enumerable.Range(0, ClosedScreens.Kept + 2).Select(_ => Screen()).ToArray();
        foreach (var screen in screens) closed.Add(screen);
        Require(closed.Count == ClosedScreens.Kept, "Ten closed screens are kept.");
        Require(closed.Take() == screens[^1] && closed.Take() == screens[^2], "The newest screen comes first.");
        while (closed.Count > 1) closed.Take();
        Require(closed.Take() == screens[2], "The two oldest screens were dropped.");
    }

    private static WorkspaceTabSnapshot Screen()
    {
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
        return new(Guid.NewGuid(), pane.Id, pane);
    }

    private static void CheckMove()
    {
        var tabs = new WorkspaceTabs();
        var sessions = Enumerable.Range(1, 3)
            .Select(process => new SessionInfo(Guid.NewGuid(), "cmd", process, 1, 1, true, false)).ToArray();
        foreach (var session in sessions) tabs.Sync(sessions, session.Id);
        var views = tabs.Views.Select(view => view.ViewId).ToArray();
        bool Order(params int[] places) => tabs.Views.Select(view => view.ViewId).SequenceEqual(places.Select(i => views[i]));

        Require(tabs.Move(views[0], 2) && Order(1, 2, 0), "A tab moves to the right.");
        Require(tabs.Move(views[0], -5) && Order(0, 1, 2), "A place before the row is the first one.");
        Require(!tabs.Move(views[2], 9) && !tabs.Move(views[1], 1) && !tabs.Move(Guid.NewGuid(), 0) && Order(0, 1, 2),
            "Nothing moves past an end, to its own place or without a tab.");
        tabs.Sync(sessions, sessions[0].Id);
        Require(Order(0, 1, 2), "Following the terminals keeps the order.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
