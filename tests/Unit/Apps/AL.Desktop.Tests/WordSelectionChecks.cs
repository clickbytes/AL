using AL.Desktop;
using AL.Session.Contracts;

internal static class WordSelectionChecks
{
    internal static void Run()
    {
        // A word next to each separator.
        foreach (var separator in " \t()[]{}<>\"'`,;|")
        {
            var next = Screen($"ab{separator}cd{separator}ef");
            Equal("cd", Word(next, 3));
            Equal("cd", Word(next, 4));
            Equal("ab", Word(next, 0));
        }
        var paths = Screen(@"at C:\src\a.cs:12 https://a.example/x?y=1&z=#2 end");
        Equal(@"C:\src\a.cs:12", Word(paths, 3));
        Equal(@"C:\src\a.cs:12", Word(paths, 16));
        Equal("https://a.example/x?y=1&z=#2", Word(paths, 30));
        Equal("(", Word(Screen("f(x)"), 1));
        Equal("", Word(Screen("a b"), 1));
        Equal("", Word(Screen("a"), 20));
        Equal("a", Word(Screen("a b"), 0));

        // A wide character at both ends of a word, asked at each of its columns.
        var wide = new TerminalFrame(1, 12, 2, 0, 0, true, false, false,
            [new TerminalRun(0, 0, " 界ab漢 x", 0xEEEEEE, 0, CellWidths: [1, 2, 1, 1, 2, 1, 1])], []);
        for (var column = 1; column <= 6; column++)
        {
            Equal(new CellSelection(new(0, 1), new(0, 6)), WordSelection.Word(wide, new(0, column)));
            Equal("界ab漢", Word(wide, column));
        }

        var rows = new TerminalFrame(1, 20, 2, 0, 0, true, false, false,
            [new TerminalRun(0, 0, "  two words", 0xEEEEEE, 0), new TerminalRun(1, 0, "next", 0xEEEEEE, 0)],
            ["older line"]);
        Equal("older", TerminalGrid.Copy(rows, WordSelection.Word(rows, new(0, 2))));
        Equal("words", TerminalGrid.Copy(rows, WordSelection.Word(rows, new(1, 8))));
        Equal("  two words", TerminalGrid.Copy(rows, WordSelection.Row(rows, new(1, 8))));
        Equal("next", TerminalGrid.Copy(rows with { Alternate = true, History = [] },
            WordSelection.Word(rows with { Alternate = true, History = [] }, new(1, 0))));

        // A drag keeps the clicked unit, forwards and backwards.
        var forward = WordSelection.Extend(rows, SelectionUnit.Word, new(1, 2), new(2, 1));
        Equal(new CellSelection(new(1, 2), new(2, 3)), forward);
        var back = WordSelection.Extend(rows, SelectionUnit.Word, new(1, 6), new(1, 3));
        Equal(new CellSelection(new(1, 10), new(1, 2)), back);
        Equal(new CellSelection(new(1, 10), new(0, 0)),
            WordSelection.Extend(rows, SelectionUnit.Word, back.Start, new(0, 1)));
        Equal(forward, WordSelection.Extend(rows, SelectionUnit.Word, forward.Start, new(2, 0)));
        Equal(new CellSelection(new(1, 0), new(2, 19)),
            WordSelection.Extend(rows, SelectionUnit.Row, new(1, 0), new(2, 4)));
        Equal(new CellSelection(new(1, 19), new(0, 0)),
            WordSelection.Extend(rows, SelectionUnit.Row, new(1, 0), new(0, 4)));
        Console.WriteLine("PASS words and rows: separators, paths, wide characters, history and drag by units");
    }

    private static TerminalFrame Screen(string text) => new(1, 80, 2, 0, 0, true, false, false,
        [new TerminalRun(0, 0, text, 0xEEEEEE, 0)], []);

    private static string Word(TerminalFrame frame, int column) =>
        TerminalGrid.Copy(frame, WordSelection.Word(frame, new(0, column)));

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
