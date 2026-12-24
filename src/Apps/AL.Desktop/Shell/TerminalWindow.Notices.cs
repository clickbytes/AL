namespace AL.Desktop;

internal sealed partial class TerminalWindow : INoticeWindow
{
    internal NoticeLog Notices { get; } = new(TimeProvider.System);

    public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
        Notices.Post(text, severity, action);
}
