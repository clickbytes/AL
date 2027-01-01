namespace AL.Desktop;

/// <summary>Coordinates the cached background count and a fresh, confirmed request to end those terminals.</summary>
internal sealed class BackgroundSessions(TerminalOwners owners, SessionController host, IWindowLife life,
    IActivity activity, IDialogs dialogs, INotices notices, AgentPaneTitle titles, Action refresh)
{
    private readonly SavedTerminalsCache saved = new(refresh);

    internal int Count()
    {
        if (!life.Ending && host.Connected)
            saved.Refresh(host.Generation, owners.OpenSessions(), host.Sessions.Select(session => session.Id),
                () => !life.Ending);
        return BackgroundTerminals.Count(host.Sessions, owners.WithPanes(), saved.Known);
    }

    internal void Changed()
    {
        saved.Invalidate();
        refresh();
    }

    internal async Task EndAsync(Func<bool> mayStart, Action<bool> setClosing)
    {
        if (!mayStart()) return;
        if (!host.Connected)
        {
            notices.Refuse("Connect to the session host first. Nothing was ended.");
            return;
        }
        IDisposable? work = null;
        setClosing(true);
        try
        {
            work = activity.Begin("Checking background terminals…");
            await new BackgroundTerminalsEnding(host, owners.WithPanes, owners.OpenSessions, async (title, text) =>
                {
                    if (!await dialogs.ConfirmAsync(title, text, "End terminals", ConfirmationKind.Destructive,
                        WorkspaceIcon.Stop)) return false;
                    work.Dispose();
                    work = activity.Begin("Ending background terminals…");
                    return true;
                },
                () => life.Ending, (text, severity) => notices.Post(text, severity), titles).RunAsync();
        }
        finally
        {
            work?.Dispose();
            setClosing(false);
            if (!life.Ending) Changed();
        }
    }
}
