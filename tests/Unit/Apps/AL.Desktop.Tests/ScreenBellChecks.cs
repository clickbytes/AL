using AL.Desktop;
using AL.Session.Contracts;

internal static class ScreenBellChecks
{
    internal static void Run()
    {
        var tabs = new WorkspaceTabs();
        var panes = new WindowPaneState();
        var first = new SessionInfo(Guid.NewGuid(), "cmd", 101, 100, 1, true, false);
        var second = first with { Id = Guid.NewGuid() };
        var other = first with { Id = Guid.NewGuid() };
        var here = Add(first);
        var away = Add(second);
        panes.DisplayedScreen = here;
        var life = new StandInLife();
        var redraw = new StandInRedraw();
        int flashes = 0, sounds = 0;
        var bells = new ScreenBells(tabs, panes, life, redraw, () => flashes++, () => sounds++);

        void Hear(BellAction action = BellAction.MarkAndSound) => bells.Hear([first, second, other], action);
        Hear();
        other = other with { Bells = 1 };
        Hear();
        Check(flashes == 0 && sounds == 0, "initial readings and other windows are silent");
        first = first with { Bells = 1 };
        second = second with { Bells = 1 };
        Hear();
        Check(flashes == 1 && sounds == 1 && redraw.Asked is ["screen tabs"], "a batch asks once");
        Check(!bells.IsMarked(here) && bells.IsMarked(away), "only the hidden screen is marked");
        panes.DisplayedScreen = away;
        Check(!bells.IsMarked(away), "showing a screen clears its mark");
        first = first with { Bells = 2 };
        Hear(BellAction.Nothing);
        Hear();
        Check(!bells.IsMarked(here) && sounds == 1, "muted counts are consumed");
        first = first with { Bells = 3 };
        Hear(BellAction.MarkTheTab);
        Check(bells.IsMarked(here) && sounds == 1 && flashes == 2, "mark without sound");
        life.Ending = true;
        first = first with { Bells = 4 };
        Hear();
        Check(flashes == 2 && sounds == 1, "closing suppresses attention");

        Guid Add(SessionInfo session)
        {
            var screen = Guid.NewGuid();
            var pane = new WorkspacePane(Guid.NewGuid(), session.Id);
            if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout))
                throw new InvalidOperationException("The saved pane was invalid.");
            panes.Layouts.Add(screen, layout);
            tabs.Add(screen);
            return screen;
        }
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Screen bell: " + what);
    }
}
