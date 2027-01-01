using AL.Desktop;
using static TerminalCheckScreen;

internal static class TerminalSelectionChecks
{
    internal static void Run()
    {
        var surface = new TerminalSurface(() => { });
        var selection = new TerminalSelection(surface);
        Same(false, selection.SelectAll());
        Same<string?>(null, selection.Text);
        surface.Frame = Frame(1, ["first row", "second row"], false, "alpha beta.gamma", "", "x y");

        // A plain click selects nothing, and a drag after it takes single cells.
        selection.Press(new(2, 2), clicks: 1);
        Same(true, selection.DropEmpty());
        Same(false, selection.Exists);
        selection.Press(new(2, 2), clicks: 1);
        Same(false, selection.Drag(new(2, 2)));
        Same(true, selection.Drag(new(2, 4)));
        Same("pha", selection.Text);
        Same(false, selection.DropEmpty());

        // Two clicks take a word and a drag after them whole words, three clicks take rows.
        selection.Press(new(2, 7), clicks: 2);
        Same("beta.gamma", selection.Text);
        Same(true, selection.Drag(new(2, 1)));
        Same("alpha beta.gamma", selection.Text);
        selection.Press(new(2, 1), clicks: 3);
        Same("alpha beta.gamma", selection.Text);
        Same(true, selection.Drag(new(4, 0)));
        Same("alpha beta.gamma" + Environment.NewLine + Environment.NewLine + "x y", selection.Text);

        // A word of one character stays, and blank rows select nothing however often they were clicked.
        selection.Press(new(4, 0), clicks: 2);
        Same(false, selection.DropEmpty());
        Same("x", selection.Text);
        selection.Press(new(3, 5), clicks: 2);
        Same(true, selection.DropEmpty());
        selection.Press(new(3, 5), clicks: 3);
        Same(true, selection.DropEmpty());

        // Earlier rows that are put in front move the selection with its text.
        selection.Press(new(1, 0), clicks: 3);
        surface.Frame = surface.Frame with { History = ["zero", "first row", "second row"] };
        selection.MoveDown(1);
        Same("second row", selection.Text);

        Same(false, selection.CopiesOnRelease);
        selection.CopyOnSelect = true;
        Same(true, selection.CopiesOnRelease);
        selection.Clear();
        Same(false, selection.CopiesOnRelease);

        // Everything that is loaded, and on the alternate screen only the screen.
        Same(true, selection.SelectAll());
        Same(new CellSelection(new(0, 0), new(6, Columns - 1)), selection.Range);
        surface.Frame = surface.Frame with { Alternate = true };
        Same(true, selection.SelectAll());
        Same(new CellSelection(new(0, 0), new(Rows - 1, Columns - 1)), selection.Range);

        // A menu does not take a very large selection.
        surface.Frame = Frame(1, History(600), false, "end") with { Columns = 1000 };
        selection.SelectAll();
        Same<string?>(null, selection.Context());
        Same(true, selection.Text!.EndsWith("end" + Environment.NewLine + Environment.NewLine +
            Environment.NewLine, StringComparison.Ordinal));
        selection.Press(new(0, 0), clicks: 3);
        Same("old 0", selection.Context());
        // A copy without a clipboard says so.
        var feedback = new PaneFeedback();
        new TerminalClipboard(feedback, () => null).CopyAsync("x").GetAwaiter().GetResult();
        Same("COPY FAILED", feedback.Text);
        Console.WriteLine("PASS terminal selection: cells, words and rows, empty clicks, moved history and the limit");
    }
}
