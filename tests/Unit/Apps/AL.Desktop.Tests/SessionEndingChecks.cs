using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class SessionEndingChecks
{
    internal static async Task RunAsync()
    {
        OwnersIncludeTheClosingWindow();
        OnlyLastWindowClosingAsks();
        await using var host = new SessionController();
        MissingAfterRestore(host);
        UnbindOnlyTheEndedSession(host);
    }

    private static void MissingAfterRestore(SessionController host)
    {
        var window = new StandInWindow(host);
        var closing = new PanesClosing();
        var missing = new MissingTerminals();
        var listed = new SessionInfo(Guid.NewGuid(), "cmd", 0, 0, 0, false, false);
        var (screen, pane) = window.Add(listed.Id);
        var (_, other) = window.Add(listed.Id);
        var owner = Guid.NewGuid();
        var restarted = Guid.NewGuid();
        using (window.Phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason)))
        {
            Check(!missing.Observe(window, closing, [listed], owner).Any(), "remember a live session during restore");
            Check(!missing.Observe(window, closing, [], restarted).Any(), "wait until restore commits");
        }
        missing.Reported(other, listed.Id);
        using (closing.Begin([pane]))
            Check(!missing.Observe(window, closing, [], restarted).Any(), "skip reported and closing panes");
        var end = missing.Observe(window, closing, [], restarted).Single();
        Check(end == new MissingTerminals.End(screen, pane, listed, owner), "the previous host owned the session");
        Check(!missing.Observe(window, closing, [], restarted).Any(), "each pane gets at most one report");
    }

    private static void UnbindOnlyTheEndedSession(SessionController host)
    {
        var window = new StandInWindow(host);
        var session = Guid.NewGuid();
        var (screen, pane) = window.Add(session);
        var layout = window.Panes.Layouts[screen];
        Check(EndedPaneDisplay.Unbind(layout, Guid.NewGuid(), session) is null, "ignore a removed pane");
        Check(EndedPaneDisplay.Unbind(layout, pane, Guid.NewGuid()) is null, "ignore an older binding");
        var unbound = EndedPaneDisplay.Unbind(layout, pane, session) ?? throw new InvalidOperationException();
        Check(unbound.Panes.Single().SessionId is null && layout.Panes.Single().SessionId == session,
            "release only the stopped session and keep the layout immutable");
        Check(EndedPaneDisplay.Unbind(unbound, pane, session) == unbound, "support an end before binding");
    }

    private static void OwnersIncludeTheClosingWindow()
    {
        var own = new Holder();
        var hidden = new Holder();
        var other = new Holder { IsClosing = true };
        var open = new List<IAgentWindow> { hidden, other };
        var owners = new TerminalOwners(own, own.Workspace.Id, () => open);
        Check(owners.OpenSessions().SetEquals([own.Workspace.Id, hidden.Workspace.Id]),
            "exclude closing peers from the saved layout lookup");
        Check(owners.WithPanes().Any(test => test(own.Terminal)) && owners.WithPanes().Any(test => test(hidden.Terminal)),
            "both own and hidden panes keep their terminals");
        open.Add(own);
        Check(owners.WithPanes().Count(test => test(own.Terminal)) == 1, "the current window is counted once");
        open.Remove(hidden);
        Check(!owners.WithPanes().Any(test => test(hidden.Terminal)), "a fresh lookup sees a closed window");
    }

    private static void OnlyLastWindowClosingAsks()
    {
        static bool Unexpected() => throw new InvalidOperationException("Notice question should not be evaluated.");
        Check(!CloseQuestions.NeedsNotice(true, 5, Unexpected, Unexpected), "skip notices on system shutdown");
        Check(!CloseQuestions.NeedsNotice(false, 0, Unexpected, Unexpected), "skip notices when nothing runs");
        Check(!CloseQuestions.NeedsNotice(false, 1, () => false, Unexpected), "another window remains");
        Check(!CloseQuestions.NeedsNotice(false, 1, () => true, () => true), "respect the user's choice");
        Check(CloseQuestions.NeedsNotice(false, 1, () => true, () => false), "ask for the last window");
    }

    private sealed class Holder : IAgentWindow, IWorkspaceWindow
    {
        internal Guid Terminal { get; } = Guid.NewGuid();
        public Guid? ViewedSession => null;
        public bool FlashesForAgents => false;
        public bool Shows(Guid session) => session == Terminal;
        public void FlashForAgent() => throw new InvalidOperationException();
        public WorkspaceContext Workspace { get; } = WorkspaceContext.Create();
        public bool IsChangingLayout => false;
        public bool IsClosing { get; init; }
        public WorkspaceWindowSnapshot? CaptureWindow() => throw new InvalidOperationException();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Closing a session: " + message);
    }
}
