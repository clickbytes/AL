namespace AL.Desktop;

/// <summary>What a window has to say, for code that is not the window.</summary>
internal interface INotices
{
    void Post(string text, NoticeSeverity severity, NoticeAction? action = null);

    /// <summary>Says why something was not done. It is the same sentence wherever it was asked for.</summary>
    void Refuse(string reason) => Post(reason, NoticeSeverity.Warning);
}
