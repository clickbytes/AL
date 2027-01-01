namespace AL.Desktop;

// What this window knows about terminals without a pane here: the count, the Explorer rows and the two questions.
internal sealed partial class TerminalWindow
{
    private SavedTerminalsCache? savedTerminals;

    private SavedTerminalsCache SavedTerminals => savedTerminals ??= new(() =>
    {
        RefreshStatusBar();
        Refresh();
    });

    /// <summary>Whether closing this window leaves the app without one. Checks replace it.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }

    // False keeps the window open.
    private async Task<bool> ConfirmRunningTerminalsAsync(CancellationToken systemShutsDown)
    {
        var running = controller.Sessions.Count(session => !session.Exited);
        var closes = Phases.SystemShutsDown || running == 0 || !(ClosesAsLastWindow?.Invoke() ??
                RunningTerminalsNotice.IsLastWindow(this, closesFrame ? frame.Members : [])) ||
            RunningTerminalsNotice.Silenced || await RunningTerminalsNotice.ShowAsync(this, Dialogs.Theme, running,
                (text, severity) => Notify(text, severity), systemShutsDown);
        // Asked last, so that a copy is cancelled only when the window really closes.
        closes = closes && await CopyCloseQuestion.AllowsAsync(this, Dialogs.Theme,
            (closesFrame ? frame.Members : [this]).Select(window => window.files.Copies), systemShutsDown);
        if (!closes) closesFrame = false;
        return closes;
    }

    private Func<Guid, bool>[] WindowsWithPanes() =>
        OpenTerminalWindows().Where(window => !ReferenceEquals(window, this)).Append(this)
            .Select(window => (Func<Guid, bool>)window.Shows).ToArray();

    private HashSet<Guid> OpenSessions() =>
        OpenTerminalWindows().OfType<IWorkspaceWindow>().Where(window => !window.IsClosing)
            .Select(window => window.Workspace.Id).Append(Workspace.Id).ToHashSet();

    private void ReadSavedTerminals()
    {
        if (closing || !controller.Connected) return;
        SavedTerminals.Refresh(controller.Generation, OpenSessions(),
            controller.Sessions.Select(session => session.Id), () => !closing);
    }

    private int TerminalsInBackground()
    {
        ReadSavedTerminals();
        return BackgroundTerminals.Count(controller.Sessions, WindowsWithPanes(), SavedTerminals.Known);
    }

    private void BackgroundTerminalsChanged()
    {
        SavedTerminals.Invalidate();
        RefreshStatusBar();
        Refresh();
    }

    private async Task EndBackgroundTerminalsAsync()
    {
        if (!MayStartClose()) return;
        if (!controller.Connected)
        {
            Notify("Connect to the session host first. Nothing was ended.", NoticeSeverity.Warning);
            return;
        }
        closingPanes = true;
        try
        {
            using var work = statusBar.Activity.Begin("Checking background terminals…");
            await new BackgroundTerminalsEnding(controller, WindowsWithPanes, OpenSessions, async (title, text) =>
                {
                    if (!await Dialogs.ConfirmAsync(title, text, "End terminals", ConfirmationKind.Destructive,
                        WorkspaceIcon.Stop)) return false;
                    work.Message = "Ending background terminals…";
                    return true;
                },
                () => closing, (text, severity) => Notify(text, severity), Services.Titles).RunAsync();
        }
        finally
        {
            closingPanes = false;
            if (!closing) BackgroundTerminalsChanged();
        }
    }
}
