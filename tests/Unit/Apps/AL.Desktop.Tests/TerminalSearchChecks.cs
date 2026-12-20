using AL.Desktop;
using AL.Session.Contracts;

internal static class TerminalSearchChecks
{
    internal static void Run()
    {
        var frame = new TerminalFrame(0, 20, 3, 0, 0, false, false, false,
            [
                new(0, 7, "ABC", 0, 0),
                new(0, 1, "界A", 0, 0, CellWidths: [2, 1]),
                new(0, 4, "BC", 0, 0),
                new(1, 0, "e\u0301", 0, 0),
            ],
            ["Zażółć", "abc"]);

        Equal([new(new(0, 0), new(0, 5))], TerminalSearch.Find(frame, "ZAŻÓŁĆ"));
        Equal(
            [new(new(1, 0), new(1, 2)), new(new(2, 3), new(2, 5)), new(new(2, 7), new(2, 9))],
            TerminalSearch.Find(frame, "abc"));
        Equal([new(new(2, 1), new(2, 5))], TerminalSearch.Find(frame, "界ABC"));
        Equal([new(new(2, 4), new(2, 9))], TerminalSearch.Find(frame, "BC ABC"));
        Equal([new(new(3, 0), new(3, 0))], TerminalSearch.Find(frame, "e\u0301"));
        Equal([new(new(0, 3), new(0, 5)), new(new(0, 7), new(0, 9))],
            TerminalSearch.Find(frame with { Alternate = true }, "abc"));
        Equal([], TerminalSearch.Find(frame, ""));
        Equal([], TerminalSearch.Find(frame, "ćabc"));
        Equal([], TerminalSearch.Find(null, "abc"));
        var paged = frame with { History = [.. Enumerable.Repeat("x", 99), "界", "end"] };
        Equal([new(new(99, 0), new(99, 1))], TerminalSearch.Find(paged, "界").Take(1).ToArray());
        if (TerminalGrid.Copy(paged, new(new(99, 0), new(100, 2))) != $"界{Environment.NewLine}end")
            throw new InvalidOperationException("Copy across history page boundary.");
        Console.WriteLine("Terminal search preserves history bounds, display cells and Unicode text.");
    }

    private static void Equal(CellSelection[] expected, IReadOnlyList<CellSelection> actual)
    {
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"Unexpected terminal matches: {string.Join(", ", actual)}.");
    }
}
