using AL.Session.Contracts;

namespace AL.Desktop;

internal enum SelectionUnit { Cell, Word, Row }

/// <summary>The cells of a word or a screen row in a frame.</summary>
internal static class WordSelection
{
    // Paths and web addresses stay whole, so ':', '.', '/' and '\' are not here.
    private const string Separators = "()[]{}<>\"'`,;|";

    /// <returns>The word around the cell. A separator is a word of its own.</returns>
    internal static CellSelection Word(TerminalFrame frame, CellPoint at)
    {
        var line = TerminalGrid.Line(frame, at.Row);
        // The second column of a wide character belongs to the column before it.
        bool Continues(int column) => column > 0 && column < line.Length && line[column] is { Length: 0 };
        bool Separates(int column)
        {
            var text = line[Continues(column) ? column - 1 : column];
            return string.IsNullOrEmpty(text) || char.IsWhiteSpace(text[0]) || Separators.Contains(text[0]);
        }
        var first = Math.Clamp(at.Column, 0, line.Length - 1);
        if (Continues(first)) first--;
        var last = first;
        if (!Separates(first))
        {
            while (first > 0 && !Separates(first - 1)) first--;
            while (last + 1 < line.Length && !Separates(last + 1)) last++;
        }
        else if (Continues(last + 1)) last++;
        return new(at with { Column = first }, at with { Column = last });
    }

    internal static CellSelection Row(TerminalFrame frame, CellPoint at) =>
        new(at with { Column = 0 }, at with { Column = frame.Columns - 1 });

    /// <summary>A drag after a double or triple click: whole units from the first one to the one under the pointer.</summary>
    /// <param name="start">Where the selection starts, which is inside the unit that was clicked.</param>
    /// <returns>A selection whose start stays at the far side of the clicked unit.</returns>
    internal static CellSelection Extend(TerminalFrame frame, SelectionUnit unit, CellPoint start, CellPoint at)
    {
        var anchor = Of(frame, unit, start);
        var over = Of(frame, unit, at);
        return over.Start.CompareTo(anchor.Start) < 0 ? new(anchor.End, over.Start) : new(anchor.Start, over.End);
    }

    private static CellSelection Of(TerminalFrame frame, SelectionUnit unit, CellPoint at) =>
        unit == SelectionUnit.Row ? Row(frame, at) : Word(frame, at);
}
