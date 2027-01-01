using AL.Desktop;
using AL.Session.Contracts;
using static Same;

internal static class TerminalGridChecks
{
    /// <summary>Two columns of wide and narrow text below one line of history.</summary>
    internal static TerminalFrame Frame() => new(5, 10, 4, 0, 0, true, false, false,
        [new TerminalRun(0, 0, "A界x", 0xEEEEEE, 0, CellWidths: [1, 2, 1])], ["prior"]);

    internal static void Run()
    {
        var cells = TerminalGrid.Cells("A界e\u0301", 2).ToArray();
        Equal((2, 1, "A"), cells[0]);
        Equal((3, 2, "界"), cells[1]);
        Equal((5, 1, "e\u0301"), cells[2]);
        Equal((4, 1, "x"), TerminalGrid.Cells("Ax", 2, [2, 1]).Last());

        var frame = Frame();
        Equal("ior" + Environment.NewLine + "A界x",
            TerminalGrid.Copy(frame, new CellSelection(new CellPoint(1, 3), new CellPoint(0, 2))));
        Equal("A界", TerminalGrid.Copy(frame with { Alternate = true },
            new CellSelection(new CellPoint(0, 0), new CellPoint(0, 2))));
        Equal("2 CHARS SELECTED", PaneFeedback.Selection(frame, new(new(1, 2), new(1, 0))));
        Equal("2 LINES SELECTED", PaneFeedback.Selection(frame, new(new(1, 2), new(0, 0))));
        Equal("1 CHAR", PaneFeedback.Amount("e\u0301"));
        Equal("2 CHARS", PaneFeedback.Amount("😀界"));
        Equal("288 LINES", PaneFeedback.Amount(string.Join("\r\n", Enumerable.Repeat("x", 288))));
        Console.WriteLine("PASS pane counts for reverse selection, Unicode, wide glyphs and 288 CRLF rows");
    }
}
