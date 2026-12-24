namespace AL.Desktop;

/// <summary>The order of a window's notices, their history and which one the status bar shows.</summary>
internal sealed class NoticeLog(TimeProvider time)
{
    internal const int Capacity = 50;
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);
    // Several connections of one window report the same event. That is one notice.
    internal static readonly TimeSpan RepeatLimit = TimeSpan.FromSeconds(2);

    private readonly List<Notice> history = [];
    private Notice? shown;

    internal event Action? Changed;

    /// <summary>Newest first.</summary>
    internal IReadOnlyList<Notice> History => history;

    /// <summary>The notice in the status bar. Information and success leave it after <see cref="Lifetime"/>.</summary>
    internal Notice? Current => shown is { } notice && Expires(notice) && Remaining(notice) <= TimeSpan.Zero ? null : shown;

    /// <summary>How long until the current notice leaves the bar by itself, or null when it stays.</summary>
    internal TimeSpan? ExpiresIn => Current is { } notice && Expires(notice) ? Remaining(notice) : null;

    internal void Post(string text, NoticeSeverity severity, NoticeAction? action = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var notice = new Notice(text, severity, action, time.GetUtcNow());
        if (history.Count > 0 && history[0] is var last && last.Text == text && notice.At - last.At < RepeatLimit)
        {
            notice = notice with
            {
                Severity = severity > last.Severity ? severity : last.Severity, Action = action ?? last.Action
            };
            history.RemoveAt(0);
            if (ReferenceEquals(shown, last)) shown = null;
        }
        history.Insert(0, notice);
        if (history.Count > Capacity) history.RemoveAt(history.Count - 1);
        // A failure waits to be dismissed. Only another failure takes its place.
        if (shown?.Severity != NoticeSeverity.Failure || notice.Severity == NoticeSeverity.Failure) shown = notice;
        Changed?.Invoke();
    }

    /// <summary>
    /// What was posted while the action ran, for a caller that also shows the result itself. Empty when nothing was.
    /// </summary>
    internal async Task<string> PostedDuringAsync(Func<Task> action)
    {
        var before = history.FirstOrDefault();
        await action();
        return history.FirstOrDefault() is { } latest && !ReferenceEquals(latest, before) ? latest.Text : "";
    }

    internal void Dismiss()
    {
        if (shown is null) return;
        shown = null;
        Changed?.Invoke();
    }

    private static bool Expires(Notice notice) => notice.Severity is NoticeSeverity.Information or NoticeSeverity.Success;

    private TimeSpan Remaining(Notice notice) => notice.At + Lifetime - time.GetUtcNow();
}
