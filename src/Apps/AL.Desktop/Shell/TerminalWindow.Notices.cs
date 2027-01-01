namespace AL.Desktop;

internal sealed partial class TerminalWindow : INoticeWindow, IEffectsWindow
{
    internal NoticeLog Notices { get; } = new(TimeProvider.System);

    public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
        Notices.Post(text, severity, action);

    // A terminal in background counts against the host limit, so the notice of a refused launch leads to those.
    private NoticeAction BackgroundAction => new("Show background terminals", ShowBackgroundTerminalsAsync);

    private Task ShowBackgroundTerminalsAsync()
    {
        if (closing) return Task.CompletedTask;
        if (tabs.Views.Count > 0) tools.ReturnToTerminal();
        else tools.Open(WorkspaceToolHost.HomePage);
        if (!sidebar.IsVisible) ToggleOverview();
        sessionOverview?.ShowAllTerminals();
        return Task.CompletedTask;
    }
}
