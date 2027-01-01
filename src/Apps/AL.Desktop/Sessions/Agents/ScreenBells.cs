using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Marks off-screen terminals and asks for attention once per change of bell counts.</summary>
internal sealed class ScreenBells(WorkspaceTabs tabs, IPanes panes, IWindowLife life, IRedraw redraw,
    Action flashIfInactive, Action play)
{
    private readonly BellNotice marks = new();

    internal bool IsMarked(Guid screen)
    {
        if (screen == panes.DisplayedScreen) marks.Open(screen);
        return marks.IsMarked(screen);
    }

    internal void Hear(IReadOnlyList<SessionInfo> sessions, BellAction action)
    {
        var rang = marks.Rang(sessions);
        if (life.Ending || rang.Count == 0 || action == BellAction.Nothing) return;
        var here = false;
        foreach (var tab in tabs.Views)
        {
            if (!panes.SessionsOf(tab).Any(rang.Contains)) continue;
            here = true;
            if (tab.ViewId != panes.DisplayedScreen) marks.Mark(tab.ViewId);
        }
        if (!here) return;
        flashIfInactive();
        if (action == BellAction.MarkAndSound) play();
        redraw.ScreenTabs();
    }
}
