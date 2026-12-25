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
        if (systemShutdown || running == 0 || !(ClosesAsLastWindow?.Invoke() ?? RunningTerminalsNotice.IsLastWindow(this)) ||
            RunningTerminalsNotice.Silenced) return true;
        return await RunningTerminalsNotice.ShowAsync(this, DialogTheme, running,
            (text, severity) => Notify(text, severity), systemShutsDown);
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

    /// <summary>Where a terminal is that this window does not have open in the screen that shows.</summary>
    private string PlacementOf(Guid session)
    {
        if (((IAgentWindow)this).Shows(session)) return "Open in another screen";
        if (OpenTerminalWindows().Any(window => !ReferenceEquals(window, this) && window.Shows(session)))
            return "Open in another window";
        ReadSavedTerminals();
        return SavedTerminals.Known.Contains(session) ? "In a saved session" : "In background";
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
            await new BackgroundTerminalsEnding(controller, WindowsWithPanes, OpenSessions,
                (title, text) => ConfirmAsync(title, text, "End terminals", ConfirmationKind.Destructive,
                    WorkspaceIcon.Stop),
                () => closing, (text, severity) => Notify(text, severity)).RunAsync();
        }
        finally
        {
            closingPanes = false;
            if (!closing) BackgroundTerminalsChanged();
        }
    }
}
