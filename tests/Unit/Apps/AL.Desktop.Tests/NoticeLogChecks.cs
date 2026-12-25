using AL.Desktop;

internal static class NoticeLogChecks
{
    internal static void Run()
    {
        OrderAndHistory();
        FailureStays();
        Expiry();
        Repeats();
        ActionsKeepTheirOwnAsync().GetAwaiter().GetResult();
        Console.WriteLine("PASS notice order, pinned failures, 10 s expiry, a history of 50 and one result per action");
    }

    // Two actions wait in dialogs at once while the host reports something else.
    private static async Task ActionsKeepTheirOwnAsync()
    {
        var log = new NoticeLog(new Clock());
        var answered = (First: new TaskCompletionSource(), Second: new TaskCompletionSource());
        var first = log.PostedByAsync(async () =>
        {
            await answered.First.Task;
            log.Post("First done", NoticeSeverity.Success);
        });
        var second = log.PostedByAsync(async () =>
        {
            log.Post("Second refused", NoticeSeverity.Warning);
            await answered.Second.Task;
        });
        var silent = log.PostedByAsync(async () => await answered.Second.Task);
        log.Post("Reconnected to the session host", NoticeSeverity.Success);
        answered.First.SetResult();
        var one = await first;
        log.Post("Connection ended", NoticeSeverity.Failure);
        answered.Second.SetResult();
        Check(one?.Text == "First done" && (await second)?.Text == "Second refused" && await silent is null,
            "An action gets only what it posted itself.");
        var inner = (Notice?)null;
        var outer = await log.PostedByAsync(async () =>
            inner = await log.PostedByAsync(() =>
            {
                log.Post("Nested", NoticeSeverity.Information);
                return Task.CompletedTask;
            }));
        Check(inner?.Text == "Nested" && outer?.Text == "Nested", "An action inside an action counts for both.");
        foreach (var (later, expected) in new[]
                 {
                     (NoticeSeverity.Information, "Refused"), (NoticeSeverity.Warning, "Then")
                 })
        {
            var strongest = await log.PostedByAsync(() =>
            {
                log.Post("Refused", NoticeSeverity.Warning);
                log.Post("Then", later);
                return Task.CompletedTask;
            });
            Check(strongest?.Text == expected, "An action answers with its most serious notice, the later of equals.");
        }
        log.Dismiss("Connection ended");
        Check(log.Current is null, "A failure that is over leaves the bar.");
        log.Post("Could not save the layout.", NoticeSeverity.Failure);
        log.Dismiss("Connection ended");
        Check(log.Current?.Text == "Could not save the layout.", "Another failure stays.");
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
