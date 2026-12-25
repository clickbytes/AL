using AL.Session.Contracts;

namespace AL.Desktop;

internal static class TerminalRowChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        SessionInfo Started(TimeSpan before) =>
            new(Guid.NewGuid(), "cmd", 4321, (now - before).UtcTicks, 1, false, false);

        var background = TerminalRowPresenter.Build(Started(TimeSpan.FromMinutes(5)), null, null, null, false, now);
        Check(background.Line == "In background · 5 min", "a terminal without a pane");
        var placed = TerminalRowPresenter.Build(Started(TimeSpan.FromHours(3)), null,
            new("Work", 2, "Logs"), "C:\\src", true, now);
        Check(placed is { Title: "Logs", Line: "Read-only · C:\\src · Work, Screen 2 · 3 h" }, "a placed terminal");
        var old = TerminalRowPresenter.Build(Started(TimeSpan.FromDays(2)) with { Exited = true }, null, null, null, false, now);
        Check(old.Line == "Ended · In background · 2 days", "an ended terminal");
        Check(!background.Line.Contains("4321") && !background.Title.Contains("4321"), "no process ID in the row");
        Console.WriteLine("PASS terminal rows: place, folder, running time and state");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
