using AL.Desktop;
using static TerminalCheckScreen;

internal static class TerminalCursorBlinkChecks
{
    internal static void Run()
    {
        var surface = new TerminalSurface(() => { });
        var focused = true;
        var attached = false;
        var redraws = 0;
        var blink = new TerminalCursorBlink(surface, () => focused, () => attached, () => redraws++);
        surface.Frame = Frame(1, [], false, "x");
        var chosen = new CursorPreference(CursorShape.Underline, true, false);
        blink.Preference = chosen;
        blink.Preference = chosen;
        Same(1, redraws);
        Same<CursorShape?>(CursorShape.Underline, blink.Shown);

        // The timer runs only for a view on screen with the focus.
        Same(false, blink.IsBlinking);
        attached = true;
        blink.Follow();
        Same(true, blink.IsBlinking);
        focused = false;
        blink.Follow();
        Same(false, blink.IsBlinking);
        focused = true;
        blink.Follow();
        blink.Stop();
        Same(false, blink.IsBlinking);
        Console.WriteLine("PASS terminal cursor blink: shape, detached view, focus and stop");
    }
}
