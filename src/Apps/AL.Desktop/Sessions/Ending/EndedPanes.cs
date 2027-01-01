using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Combines end notifications from a pane, early launch failures and changes to the host list.</summary>
internal sealed class EndedPanes(IOpenWindow window, IActivePane active, WindowNavigationState navigation,
    PanesClosing panesClosing, Action<Guid, Guid, bool> scheduleClose, EndedPaneDisplay display)
{
    private readonly MissingTerminals missing = new();

    internal void ShowPaneEnd(Guid screen, Guid pane, SessionInfo session, Guid generation, SessionEnd? end,
        TerminalFrame? last)
    {
        if (window.Phases.IsClosing) return;
        missing.Reported(pane, session.Id);
        var offer = EndedPaneRule.Decide(session.Shell, display.Name(pane, session), end, hostRestarted: false,
            display.HasAccount(pane, session));
        // A close that is under way removes the pane itself.
        if (offer is null || !panesClosing.Finished(pane).IsCompleted)
        {
            scheduleClose(screen, pane, window.Panes.DisplayedScreen == screen);
            return;
        }
        var typing = window.Panes.Views.GetValueOrDefault(pane)?.Terminal.IsFocused == true;
        if (display.Keep(screen, pane, session, generation) is not { } view) return;
        navigation.Invalidate();
        display.Offer(screen, pane, view, session, offer, last);
        if (typing && window.Panes.DisplayedScreen == screen) active.Terminal.Focus();
    }

    /// <summary>
    /// For a terminal that ended before its pane could show it. False when the host knows of no end, or when the pane
    /// must not close by itself and the rule would close it.
    /// </summary>
    internal async Task<bool> ShowEarlyEndAsync(Guid screen, Guid pane, Guid session, Guid generation,
        bool closesByRule = true)
    {
        if (await window.Host.ReadEndAsync(session) is not { } end) return false;
        var info = new SessionInfo(session, end.Shell, 0, 0, 0, false, true);
        if (!closesByRule && EndedPaneRule.Decide(info.Shell, display.Name(pane, info), end, false,
            display.HasAccount(pane, info)) is null) return false;
        ShowPaneEnd(screen, pane, info, generation, end, end.Frame);
        return true;
    }

    // A screen that is not read learns of the end of its terminal only from the host's list.
    internal void KeepGoneTerminals(IReadOnlyList<SessionInfo> entries, bool connected)
    {
        if (window.Phases.IsClosing || !connected) return;
        var generation = window.Host.Generation;
        // Replacing a pane may change the layout while the list is being processed.
        foreach (var end in missing.Observe(window, panesClosing, entries, generation).ToArray())
            KeepGone(end.Screen, end.Pane, end.Session, end.Generation, restarted: end.Generation != generation);
    }

    // The pane is kept at once, and what it says follows when the host has answered.
    private void KeepGone(Guid screen, Guid pane, SessionInfo session, Guid generation, bool restarted)
    {
        if (display.Keep(screen, pane, session, generation) is not { } view) return;
        navigation.Invalidate();
        if (restarted)
        {
            display.Offer(screen, pane, view, session,
                EndedPaneRule.Decide(session.Shell, display.Name(pane, session), null, hostRestarted: true,
                    display.HasAccount(pane, session))!, null);
            return;
        }
        _ = UiCommand.RunAsync(AskAsync, "Read how a terminal ended");

        async Task AskAsync()
        {
            var end = await window.Host.ReadEndAsync(session.Id);
            if (window.Phases.IsClosing || window.Panes.Views.GetValueOrDefault(pane) != view) return;
            if (EndedPaneRule.Decide(session.Shell, display.Name(pane, session), end, false, display.HasAccount(pane, session))
                is { } offer)
                display.Offer(screen, pane, view, session, offer, end?.Frame);
            else scheduleClose(screen, pane, window.Panes.DisplayedScreen == screen);
        }
    }
}
