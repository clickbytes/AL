using AL.Desktop;
using AL.Session.Contracts;

internal static class CursorAppearanceChecks
{
    internal static void Run()
    {
        var chosen = new CursorPreference(CursorShape.Underline, true, false);
        Require(Choose(chosen, 0, false) == (CursorShape.Underline, true), "Without a request the setting applies.");
        foreach (var (style, shape) in new[] { (1, CursorShape.Block), (3, CursorShape.Underline), (5, CursorShape.Bar) })
        {
            Require(Choose(chosen, style, true) == (shape, true), "A program chooses the shape and the blink.");
            Require(Choose(chosen, style + 1, false) == (shape, false), "A program turns blinking off.");
        }
        var frame = Frame(1, true);
        Require(!CursorAppearance.Choose(chosen, frame, false, false).Blinks, "No blink without focus.");
        Require(!CursorAppearance.Choose(chosen, frame, true, true).Blinks, "No blink with reduced effects.");
        Require(!CursorAppearance.Choose(chosen with { ReducedEffects = true }, frame, true, false).Blinks,
            "No blink when the person reduced effects.");

        var bells = new BellNotice();
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false, Bells: 2);
        Require(bells.Rang([session]).Count == 0, "Bells of the past mark nothing.");
        Require(bells.Rang([session]).Count == 0, "The same count rings no more.");
        Require(bells.Rang([session with { Bells = 3 }]).Contains(session.Id), "A higher count rings.");
        var screen = Guid.NewGuid();
        bells.Mark(screen);
        Require(bells.IsMarked(screen), "A screen keeps its mark.");
        bells.Open(screen);
        Require(!bells.IsMarked(screen), "Opening a screen clears its mark.");
        Console.WriteLine("PASS the cursor follows the program over the setting, and bells mark only new rings");
    }

    private static (CursorShape, bool) Choose(CursorPreference preference, int style, bool blinking) =>
        CursorAppearance.Choose(preference, Frame(style, blinking), true, false);

    private static TerminalFrame Frame(int style, bool blinking) =>
        new(0, 10, 2, 0, 0, true, false, false, [], [], CursorStyle: style, CursorBlinking: blinking);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
