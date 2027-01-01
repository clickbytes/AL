namespace AL.Desktop;

/// <summary>The order of a window's notices, their history and which one the status bar shows.</summary>
internal sealed class NoticeLog(TimeProvider time) : INotices
{
    internal const int Capacity = 50;
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);
    // Several connections of one window report the same event. That is one notice.
    internal static readonly TimeSpan RepeatLimit = TimeSpan.FromSeconds(2);

    private readonly List<Notice> history = [];
    private readonly HashSet<Notice> hidden = new(ReferenceEqualityComparer.Instance);
    // Flows with the action that opened it, so nothing posted elsewhere can reach it.
    private readonly AsyncLocal<ActionNotices?> running = new();
    private Notice? shown;

    internal event Action? Changed;

    /// <summary>Newest first.</summary>
    internal IReadOnlyList<Notice> History => history;
    internal int Unseen => hidden.Count;

    internal void MarkRead()
    {
        if (hidden.Count == 0) return;
        hidden.Clear();
        Changed?.Invoke();
    }

    /// <summary>The notice in the status bar. Information and success leave it after <see cref="Lifetime"/>.</summary>
    internal Notice? Current => shown is { } notice && Expires(notice) && Remaining(notice) <= TimeSpan.Zero ? null : shown;

    /// <summary>How long until the current notice leaves the bar by itself, or null when it stays.</summary>
    internal TimeSpan? ExpiresIn => Current is { } notice && Expires(notice) ? Remaining(notice) : null;

    public void Post(string text, NoticeSeverity severity, NoticeAction? action = null)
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
            hidden.Remove(last);
            if (ReferenceEquals(shown, last)) shown = null;
        }
        history.Insert(0, notice);
        if (history.Count > Capacity)
        {
            hidden.Remove(history[^1]);
            history.RemoveAt(history.Count - 1);
        }
        // A failure waits to be dismissed. Only another failure takes its place.
        if (shown?.Severity != NoticeSeverity.Failure || notice.Severity == NoticeSeverity.Failure) shown = notice;
        else hidden.Add(notice);
        for (var own = running.Value; own is not null; own = own.Outer)
            if (!own.Ended) own.Keep(notice);
        Changed?.Invoke();
    }

    /// <summary>
    /// The most serious notice that the action itself posted, the later one among equals, or null. For a caller that
    /// also shows the result of the action. What other work posts meanwhile is not the action's.
    /// </summary>
    internal async Task<Notice?> PostedByAsync(Func<Task> action)
    {
        var own = new ActionNotices(running.Value);
        // An async method restores the value for its caller when it returns.
        running.Value = own;
        try
        {
            await action();
            return own.Strongest;
        }
        finally { own.Ended = true; }
    }

    internal void Dismiss()
    {
        if (shown is null) return;
        shown = null;
        Changed?.Invoke();
    }

    /// <summary>Removes a failure from the bar once what it reported is over.</summary>
    internal void Dismiss(string failure)
    {
        if (shown is { Severity: NoticeSeverity.Failure } current && current.Text == failure) Dismiss();
    }

    private static bool Expires(Notice notice) => notice.Severity is NoticeSeverity.Information or NoticeSeverity.Success;

    private TimeSpan Remaining(Notice notice) => notice.At + Lifetime - time.GetUtcNow();

    private sealed class ActionNotices(ActionNotices? outer)
    {
        internal ActionNotices? Outer => outer;
        internal Notice? Strongest { get; private set; }
        internal bool Ended { get; set; }

        internal void Keep(Notice notice)
        {
            if (Strongest is null || notice.Severity >= Strongest.Severity) Strongest = notice;
        }
    }
}
