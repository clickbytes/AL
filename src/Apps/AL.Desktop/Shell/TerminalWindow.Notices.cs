namespace AL.Desktop;

internal sealed partial class TerminalWindow : INoticeWindow
{
    internal NoticeLog Notices { get; } = new(TimeProvider.System);

    public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
        Notices.Post(text, severity, action ?? ActionFor(text));

    // The limit is refused on many paths, and each says it with the text of its code. A terminal in background
    // counts against the limit, so the notice leads to those.
    private NoticeAction? ActionFor(string text) =>
        text == SessionFailure.Describe(AL.Session.Contracts.SessionErrorCodes.SessionLimit)
            ? new NoticeAction("Show background terminals", ShowBackgroundTerminalsAsync) : null;

    private async Task ShowBackgroundTerminalsAsync()
    {
        if (closing || !await tools.ReturnToTerminalAsync()) return;
        if (!sidebar.IsVisible) ToggleOverview();
        sessionOverview?.ShowAllTerminals();
    }
}
