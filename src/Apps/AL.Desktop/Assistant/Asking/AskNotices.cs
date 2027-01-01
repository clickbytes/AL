namespace AL.Desktop;

/// <summary>Tells about a question while the panel is hidden: a mark on the launcher, a notice and a cue.</summary>
internal sealed class AskNotices(Func<bool> connected, Func<bool> visible, Func<bool> busy, Action<string?> mark,
    Action<string, NoticeSeverity> notify, Action<AssistantCue> cue)
{
    private string? unread;

    internal bool Unread => unread is not null;
    internal void Forget() => unread = null;

    internal void Sync()
    {
        if (!connected()) return;
        if (visible()) unread = null;
        mark(visible() ? null : unread ?? (busy() ? "…" : null));
    }

    /// <summary>An answer or a failure is ready.</summary>
    internal void Answer(bool failed)
    {
        if (!connected()) return;
        cue(failed ? AssistantCue.Error : AssistantCue.Answer);
        if (visible()) return;
        unread = failed ? "!" : "✓";
        notify(failed ? "Ask AL could not finish" : "Ask AL · Answer ready",
            failed ? NoticeSeverity.Warning : NoticeSeverity.Success);
    }

    /// <summary>A question ended without an answer.</summary>
    internal void Outcome(string message)
    {
        if (!connected() || visible()) return;
        unread = "!";
        notify("Ask AL · " + message, NoticeSeverity.Information);
    }
}
