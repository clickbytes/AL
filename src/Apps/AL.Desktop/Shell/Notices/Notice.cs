namespace AL.Desktop;

/// <summary>Ordered from the least to the most severe.</summary>
internal enum NoticeSeverity { Information, Success, Warning, Failure }

/// <summary>The one thing a person can do about a notice.</summary>
internal sealed record NoticeAction(string Label, Func<Task> Run);

/// <summary>What the window has to say: the result of an action, a refusal or a failure.</summary>
internal sealed record Notice(string Text, NoticeSeverity Severity, NoticeAction? Action, DateTimeOffset At);

/// <summary>A window that keeps notices, for views that are not the window itself.</summary>
internal interface INoticeWindow
{
    /// <summary>False while another window of the same frame is shown in its place.</summary>
    bool IsShownInFrame => true;

    void Notify(string text, NoticeSeverity severity, NoticeAction? action = null);
}
