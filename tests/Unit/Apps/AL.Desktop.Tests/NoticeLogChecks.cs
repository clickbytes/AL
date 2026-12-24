using AL.Desktop;

internal static class NoticeLogChecks
{
    internal static void Run()
    {
        OrderAndHistory();
        FailureStays();
        Expiry();
        Repeats();
        Console.WriteLine("PASS notice order, pinned failures, 10 s expiry and a history of 50");
    }

    private static void OrderAndHistory()
    {
        var clock = new Clock();
        var log = new NoticeLog(clock);
        var changes = 0;
        log.Changed += () => changes++;
        log.Post("", NoticeSeverity.Failure);
        Check(log.Current is null && log.History.Count == 0 && changes == 0, "An empty text is not a notice.");
        for (var index = 1; index <= NoticeLog.Capacity; index++) log.Post($"Notice {index}", NoticeSeverity.Warning);
        Check(log.History.Count == 50 && log.History[0].Text == "Notice 50" && log.History[^1].Text == "Notice 1",
            "The history lists the last 50 notices, newest first.");
        log.Post("Notice 51", NoticeSeverity.Warning);
        Check(log.History.Count == 50 && log.History[0].Text == "Notice 51" && log.History[^1].Text == "Notice 2",
            "The 51st notice drops the oldest.");
        Check(changes == 51 && log.Current == log.History[0] && log.Current!.At == clock.GetUtcNow(),
            "Each notice is announced once, shown, and keeps its time.");
    }

    private static void FailureStays()
    {
        var clock = new Clock();
        var log = new NoticeLog(clock);
        var ran = false;
        var action = new NoticeAction("Open log folder", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        log.Post("It failed", NoticeSeverity.Failure, action);
        clock.Advance(TimeSpan.FromHours(1));
        foreach (var severity in new[] { NoticeSeverity.Information, NoticeSeverity.Success, NoticeSeverity.Warning })
            log.Post(severity.ToString(), severity);
        Check(log.Current?.Text == "It failed" && log.ExpiresIn is null && log.History.Count == 4,
            "A failure stays in the bar; later results go to the history.");
        log.Current!.Action!.Run();
        Check(ran, "The notice keeps its action.");
        log.Post("It failed again", NoticeSeverity.Failure);
        Check(log.Current?.Text == "It failed again", "A newer failure takes the place of an older one.");
        log.Dismiss();
        Check(log.Current is null && log.History.Count == 5, "Dismiss empties the bar and keeps the history.");
    }

    private static void Expiry()
    {
        var clock = new Clock();
        var log = new NoticeLog(clock);
        foreach (var severity in new[] { NoticeSeverity.Information, NoticeSeverity.Success })
        {
            log.Post(severity.ToString(), severity);
            clock.Advance(TimeSpan.FromSeconds(9));
            Check(log.Current?.Text == severity.ToString() && log.ExpiresIn == TimeSpan.FromSeconds(1),
                "A result is still shown after 9 seconds.");
            clock.Advance(TimeSpan.FromSeconds(1));
            Check(log.Current is null && log.ExpiresIn is null && log.History[0].Text == severity.ToString(),
                "After 10 seconds it leaves the bar and stays in the history.");
        }
        log.Post("Refused", NoticeSeverity.Warning);
        clock.Advance(TimeSpan.FromHours(1));
        Check(log.Current?.Text == "Refused" && log.ExpiresIn is null, "A warning waits for another notice.");
        log.Post("Done", NoticeSeverity.Success);
        Check(log.Current?.Text == "Done", "Another notice replaces a warning.");
    }

    private static void Repeats()
    {
        var clock = new Clock();
        var log = new NoticeLog(clock);
        log.Post("Connection ended", NoticeSeverity.Failure);
        log.Post("Connection ended", NoticeSeverity.Warning);
        Check(log.History.Count == 1 && log.Current?.Severity == NoticeSeverity.Failure,
            "The same text reported at once by several connections is one notice.");
        clock.Advance(NoticeLog.RepeatLimit);
        log.Post("Connection ended", NoticeSeverity.Failure);
        Check(log.History.Count == 2, "A later repeat is a new notice.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        internal void Advance(TimeSpan time) => now += time;
    }
}
