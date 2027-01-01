using AL.Desktop;
using AL.Session.Contracts;
using static TerminalCheckScreen;

internal static class TerminalScrollbackChecks
{
    internal static void Run()
    {
        var surface = new TerminalSurface(() => { });
        var selection = new TerminalSelection(surface);
        var feedback = new PaneFeedback();
        var changes = new List<FrameChange>();
        var scrollback = Scrollback(surface, selection, feedback, changes.Add);

        scrollback.Scroll(3);
        Same(0, scrollback.Offset);
        scrollback.Show(Frame(1, History(10), false, "live"));
        Same(new FrameChange(surface.Frame, true, true), changes[^1]);

        scrollback.Scroll(4);
        Same(4, scrollback.Offset);
        Same("↑ 4 LINES ABOVE", feedback.Text);
        scrollback.Scroll(100);
        Same(10, scrollback.Offset);
        scrollback.Scroll(-7);
        Same(3, scrollback.Offset);

        // Rows that arrive below keep the same rows in view, and the pane counts them.
        selection.SelectAll();
        scrollback.Show(Frame(2, History(12), false, "live"));
        Same(new FrameChange(surface.Frame, true, false), changes[^1]);
        Same(false, selection.Exists);
        Same(5, scrollback.Offset);
        scrollback.Report();
        Same("↑ 5  ·  ↓ 2 NEW LINES", feedback.Text);
        // A full history keeps its length, so only that something changed can be said.
        scrollback.Show(Frame(3, History(12, "newer"), false, "live"));
        scrollback.Report();
        Same("↑ 5  ·  ↓ NEW OUTPUT", feedback.Text);
        // The live screen forgets what arrived.
        scrollback.ScrollToBottom();
        Same(0, scrollback.Offset);
        Same<string?>(null, feedback.Text);
        scrollback.Scroll(2);
        Same("↑ 2 LINES ABOVE", feedback.Text);

        // The same frame again changes nothing.
        var shown = surface.Frame;
        scrollback.Show(shown);
        Same(new FrameChange(shown, false, false), changes[^1]);
        Same(2, scrollback.Offset);

        // Typed input goes back to the live screen without a selection.
        selection.SelectAll();
        scrollback.ReturnForInput();
        Same(0, scrollback.Offset);
        Same(false, selection.Exists);
        Same<string?>(null, feedback.Text);

        // A search result moves the view only when asked, and only when it is outside of it.
        var hit = new CellSelection(new(6, 0), new(6, 2));
        scrollback.Reveal(hit, reveal: false);
        Same(0, scrollback.Offset);
        // The match gets to the middle: 12 rows of history, row 6, half of 4 screen rows.
        scrollback.Reveal(hit, reveal: true);
        Same(8, scrollback.Offset);
        scrollback.Reveal(new CellSelection(new(7, 0), new(7, 2)), reveal: true);
        Same(8, scrollback.Offset);

        // A jump to a loaded row, as a prompt jump makes it.
        scrollback.MoveUpToAsync(7).GetAwaiter().GetResult();
        Same(7, scrollback.Offset);
        Same("↑ 7 LINES ABOVE", feedback.Text);

        // Another screen starts at the bottom.
        selection.SelectAll();
        scrollback.Show(Frame(5, [], true, "full screen"));
        Same(new FrameChange(surface.Frame, true, true), changes[^1]);
        Same(0, scrollback.Offset);
        Same(false, selection.Exists);
        scrollback.Scroll(3);
        Same(0, scrollback.Offset);
        scrollback.Show(null);
        Same<TerminalFrame?>(null, surface.Frame);
        Same(false, scrollback.CanLoadEarlier);
        Same(TerminalInputModes.Default, scrollback.InputModes);
        Console.WriteLine("PASS terminal scrollback: position, arriving output, reset, input, search and jumps");
    }
}
