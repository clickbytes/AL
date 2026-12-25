using AL.Desktop;
using AL.Session.Contracts;

internal static class BackgroundTerminalChecks
{
    internal static void Run()
    {
        var shown = Session(exited: false);
        var elsewhere = Session(exited: false);
        var unshown = Session(exited: false);
        SessionInfo[] host = [shown, elsewhere, unshown, Session(exited: true)];
        Func<Guid, bool>[] windows = [id => id == shown.Id, id => id == elsewhere.Id];

        Check(BackgroundTerminals.Count(host, windows) == 1, "A running terminal that no window shows is counted.");
        Check(BackgroundTerminals.Count(host, [windows[0]]) == 2, "Each open window hides only what it shows.");
        Check(BackgroundTerminals.Count(host, []) == 3 && BackgroundTerminals.Count([], windows) == 0,
            "An ended terminal is never in the background.");
        Check(BackgroundTerminals.Count(host, windows, new HashSet<Guid> { unshown.Id }) == 0 &&
            BackgroundTerminals.Find(host, [], new HashSet<Guid> { shown.Id }).Select(session => session.Id)
                .SequenceEqual([elsewhere.Id, unshown.Id]),
            "A terminal that a saved session still has a pane for is not in the background.");
        Console.WriteLine("PASS terminals in the background are the running ones without a pane in any window");
    }

    private static SessionInfo Session(bool exited) => new(Guid.NewGuid(), "cmd", 1, 1, 1, false, exited);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
