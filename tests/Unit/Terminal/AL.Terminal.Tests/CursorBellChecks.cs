using AL.Terminal;

internal static class CursorBellChecks
{
    internal static void Run()
    {
        CheckCursor();
        CheckBell();
        CheckCapacity();
        Console.WriteLine("PASS frames carry the requested cursor and the screen counts bells");
    }

    private static void CheckCursor()
    {
        using var screen = new TerminalScreen(30, 5);
        (int, bool) Cursor()
        {
            var frame = screen.Snapshot(-1);
            return (frame.CursorStyle, frame.CursorBlinking);
        }
        void Feed(string text) => screen.Feed(System.Text.Encoding.ASCII.GetBytes(text));

        Require(Cursor() == (0, false), "No cursor is requested at the start.");
        foreach (var (style, blinks) in new[] { (1, true), (2, false), (3, true), (4, false), (5, true), (6, false) })
        {
            Feed($"\e[{style} q");
            Require(Cursor() == (style, blinks), $"DECSCUSR {style} is carried with its blink.");
        }
        Feed("\e[?12h");
        Require(Cursor() == (6, true), "Mode 12 turns blinking on.");
        Feed("\e[?12l");
        Require(Cursor() == (6, false), "Mode 12 turns blinking off.");
        foreach (var restore in new[] { "\e[0 q", "\e[ q", "\e[!p", "\ec" })
        {
            Feed("\e[3 q");
            Feed(restore);
            Require(Cursor() == (0, false), "The default is restored: " + restore.Replace("\e", "ESC "));
        }
    }

    private static void CheckBell()
    {
        using var screen = new TerminalScreen(30, 5);
        screen.Feed("a\a b\a\a"u8);
        Require(screen.Bells == 3, "Each BEL counts, also several in one read.");
        screen.Feed("\e]0;title\a"u8);
        Require(screen.Bells == 3, "The BEL that ends an OSC rings no bell.");
        var before = screen.Offset;
        screen.Feed("\a"u8);
        Require(screen.Bells == 4 && screen.Offset > before, "A bell alone moves the offset.");
        screen.Feed("\e[?2026h\a"u8);
        Require(screen.Bells == 5 && screen.Held is not null, "A bell counts while a frame is held.");
    }

    private static void CheckCapacity()
    {
        using var screen = new TerminalScreen(30, 5, historyCapacity: 1_000);
        screen.Feed(System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("line\r\n", 1_100))));
        Require(screen.ReadPage(screen.Offset, 0, 1).Total == 1_000, "A terminal keeps the chosen number of lines.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
